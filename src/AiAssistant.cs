using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ICTCKey
{
    // Xử lý văn bản bằng AI: hỗ trợ chế độ cục bộ (không cần mạng) và Gemini / OpenAI / Ollama.
    internal static class AiService
    {
        public static readonly string[] Providers = { "Cục bộ (Không cần mạng)", "Google Gemini", "OpenAI / Tương thích", "Ollama cục bộ" };
        public static readonly string[] Tasks =
        {
            "Sửa chính tả & diễn đạt",
            "Văn phong hành chính",
            "Tóm tắt ngắn gọn",
            "Mở rộng chi tiết",
            "Dịch Việt ↔ Anh",
            "Soạn theo yêu cầu"
        };

        private static readonly string[] Instructions =
        {
            "Sửa lỗi chính tả, dấu câu, khoảng trắng và cải thiện diễn đạt tiếng Việt tự nhiên, mạch lạc. Giữ nguyên ý chính và chỉ trả về văn bản đã chỉnh sửa, không giải thích thêm.",
            "Viết lại văn bản theo văn phong hành chính công vụ Việt Nam trang trọng, rõ ràng, chuẩn mực, ngắn gọn. Chỉ trả về văn bản đã viết lại.",
            "Tóm tắt ngắn gọn các ý chính của văn bản bằng tiếng Việt dưới dạng gạch đầu dòng súc tích. Chỉ trả về phần tóm tắt.",
            "Mở rộng các ý ngắn sau thành văn bản hoàn chỉnh, lịch sự, rõ ràng bằng tiếng Việt. Chỉ trả về văn bản hoàn chỉnh.",
            "Nếu văn bản là tiếng Việt hãy dịch sang tiếng Anh tự nhiên, chuyên nghiệp; nếu là tiếng Anh hãy dịch sang tiếng Việt tự nhiên. Chỉ trả về bản dịch.",
            "Thực hiện yêu cầu của người dùng bằng tiếng Việt rõ ràng, súc tích, chuyên nghiệp."
        };

        static AiService()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { }
        }

        public static Task<string> RunAsync(InputSettings settings, int taskIndex, string input)
        {
            if (String.IsNullOrWhiteSpace(input))
                return Task.FromResult("");

            int provider = settings.AiProvider;
            string apiKey = (settings.AiApiKey ?? "").Trim();
            if (provider == 0 || ((provider == 1 || provider == 2) && apiKey.Length == 0))
                return Task.Run(() => RunLocal(taskIndex, input, provider != 0));

            string instruction = Instructions[Math.Max(0, Math.Min(Instructions.Length - 1, taskIndex))];
            string prompt = taskIndex == 5 ? input.Trim() : instruction + "\n\nVăn bản:\n" + input.Trim();
            return Task.Run(() =>
            {
                switch (provider)
                {
                    case 1: return CallGemini(settings, prompt);
                    case 2: return CallOpenAi(settings, instruction, input.Trim(), taskIndex == 5);
                    case 3: return CallOllama(settings, instruction, input.Trim(), taskIndex == 5);
                    default: return RunLocal(taskIndex, input, false);
                }
            });
        }

        // Chế độ cục bộ: sửa toàn bộ lỗi chính tả/dấu câu/diễn đạt bằng Proofreader + chuẩn hóa câu & thể thức.
        private static string RunLocal(int taskIndex, string input, bool missingKey)
        {
            if (taskIndex == 4 || taskIndex == 5)
            {
                string hint = missingKey ? "Chưa nhập API key. " : "";
                return hint + "Tác vụ “" + Tasks[taskIndex] + "” cần kết nối AI (Gemini, OpenAI hoặc Ollama). Bấm “Cài đặt AI” để cấu hình.";
            }

            string text = input.Normalize(NormalizationForm.FormC).Replace("\r\n", "\n");
            // Áp dụng toàn bộ gợi ý của Proofreader theo thứ tự từ cuối về đầu.
            for (int pass = 0; pass < 4; pass++)
            {
                var suggestions = Proofreader.Review(text);
                if (suggestions.Count == 0) break;
                for (int i = suggestions.Count - 1; i >= 0; i--)
                    text = suggestions[i].Apply(text);
            }
            text = Regex.Replace(text, @"[ \t]+\n", "\n");
            text = Regex.Replace(text, @"\n{3,}", "\n\n").Trim();

            if (taskIndex == 0)
            {
                text = CapitalizeSentences(text);
                return text;
            }
            if (taskIndex == 1)
            {
                text = CapitalizeSentences(text);
                if (!text.StartsWith("Kính gửi", StringComparison.OrdinalIgnoreCase) &&
                    !text.StartsWith("Kính mời", StringComparison.OrdinalIgnoreCase) &&
                    !text.StartsWith("Trân trọng", StringComparison.OrdinalIgnoreCase))
                    text = "Kính gửi Quý cơ quan/Đơn vị,\n\n" + text + "\n\nTrân trọng./.";
                return text;
            }
            if (taskIndex == 2)
            {
                var sentences = Regex.Split(text, @"(?<=[\.\!\?\n])\s+")
                    .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                var top = sentences.Take(Math.Min(4, sentences.Count)).Select(s => "• " + CapitalizeSentences(s));
                return String.Join("\n", top);
            }
            if (taskIndex == 3)
            {
                var lines = text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                var sb = new StringBuilder();
                sb.AppendLine("Kính gửi Anh/Chị,");
                sb.AppendLine();
                sb.AppendLine("Về nội dung trao đổi, xin gửi thông tin chi tiết như sau:");
                foreach (string line in lines) sb.AppendLine("- " + CapitalizeSentences(line.TrimStart('-', '•', '*', ' ')));
                sb.AppendLine();
                sb.Append("Rất mong nhận được phản hồi. Trân trọng.");
                return sb.ToString();
            }
            return text;
        }

        private static string CapitalizeSentences(string text)
        {
            if (String.IsNullOrEmpty(text)) return "";
            var vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
            var sb = new StringBuilder(text.Length);
            bool start = true;
            foreach (char c in text)
            {
                if (start && Char.IsLetter(c)) { sb.Append(Char.ToUpper(c, vi)); start = false; continue; }
                sb.Append(c);
                if (c == '.' || c == '!' || c == '?' || c == '\n') start = true;
                else if (!Char.IsWhiteSpace(c)) start = false;
            }
            return sb.ToString();
        }

        private static string CallGemini(InputSettings settings, string prompt)
        {
            string model = String.IsNullOrWhiteSpace(settings.AiModel) ? "gemini-2.5-flash" : settings.AiModel.Trim();
            string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(model) +
                ":generateContent?key=" + Uri.EscapeDataString(settings.AiApiKey.Trim());
            var payload = new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } }
            };
            string response = PostJson(url, payload, null);
            var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(response);
            var candidates = json != null && json.ContainsKey("candidates") ? json["candidates"] as object[] : null;
            if (candidates != null && candidates.Length > 0)
            {
                var first = candidates[0] as Dictionary<string, object>;
                var content = first != null && first.ContainsKey("content") ? first["content"] as Dictionary<string, object> : null;
                var parts = content != null && content.ContainsKey("parts") ? content["parts"] as object[] : null;
                if (parts != null && parts.Length > 0)
                {
                    var part = parts[0] as Dictionary<string, object>;
                    if (part != null && part.ContainsKey("text")) return (part["text"] ?? "").ToString().Trim();
                }
            }
            throw new InvalidOperationException("Gemini không trả về nội dung văn bản.");
        }

        private static string CallOpenAi(InputSettings settings, string systemPrompt, string userText, bool freeForm)
        {
            string url = String.IsNullOrWhiteSpace(settings.AiEndpoint) ? "https://api.openai.com/v1/chat/completions" : settings.AiEndpoint.Trim();
            string model = String.IsNullOrWhiteSpace(settings.AiModel) ? "gpt-4o-mini" : settings.AiModel.Trim();
            var payload = new
            {
                model = model,
                messages = new[]
                {
                    new { role = "system", content = freeForm ? "Bạn là trợ lý soạn thảo văn bản tiếng Việt chuyên nghiệp." : systemPrompt },
                    new { role = "user", content = userText }
                }
            };
            string response = PostJson(url, payload, "Bearer " + settings.AiApiKey.Trim());
            var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(response);
            var choices = json != null && json.ContainsKey("choices") ? json["choices"] as object[] : null;
            if (choices != null && choices.Length > 0)
            {
                var first = choices[0] as Dictionary<string, object>;
                var msg = first != null && first.ContainsKey("message") ? first["message"] as Dictionary<string, object> : null;
                if (msg != null && msg.ContainsKey("content")) return (msg["content"] ?? "").ToString().Trim();
            }
            throw new InvalidOperationException("API không trả về nội dung văn bản.");
        }

        private static string CallOllama(InputSettings settings, string systemPrompt, string userText, bool freeForm)
        {
            string url = String.IsNullOrWhiteSpace(settings.AiEndpoint) ? "http://localhost:11434/api/chat" : settings.AiEndpoint.Trim();
            string model = String.IsNullOrWhiteSpace(settings.AiModel) ? "llama3.2" : settings.AiModel.Trim();
            var payload = new
            {
                model = model,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = freeForm ? "Bạn là trợ lý soạn thảo văn bản tiếng Việt chuyên nghiệp." : systemPrompt },
                    new { role = "user", content = userText }
                }
            };
            string response = PostJson(url, payload, null);
            var json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(response);
            var msg = json != null && json.ContainsKey("message") ? json["message"] as Dictionary<string, object> : null;
            if (msg != null && msg.ContainsKey("content")) return (msg["content"] ?? "").ToString().Trim();
            throw new InvalidOperationException("Ollama không trả về nội dung văn bản.");
        }

        private static string PostJson(string url, object payload, string authHeader)
        {
            var serializer = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
            byte[] body = Encoding.UTF8.GetBytes(serializer.Serialize(payload));
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST";
            request.ContentType = "application/json; charset=utf-8";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            if (!String.IsNullOrEmpty(authHeader)) request.Headers[HttpRequestHeader.Authorization] = authHeader;
            using (var stream = request.GetRequestStream()) stream.Write(body, 0, body.Length);
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return reader.ReadToEnd();
            }
            catch (WebException ex)
            {
                string detail = ex.Message;
                if (ex.Response != null)
                {
                    try
                    {
                        using (var reader = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8))
                        {
                            string err = reader.ReadToEnd();
                            if (err.Length > 0) detail = err.Length > 220 ? err.Substring(0, 220) + "…" : err;
                        }
                    }
                    catch (Exception) { }
                }
                throw new InvalidOperationException("Lỗi kết nối AI: " + detail);
            }
        }
    }

    // Thẻ "Trợ lý AI" gọn, trực quan: chọn tác vụ 1 chạm, nhập/dán văn bản, xử lý ngay.
    internal sealed class AiTab : Panel
    {
        private readonly Core core;
        private readonly ComboBox taskBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        private readonly TextBox inputBox = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true, AccessibleName = "Nội dung cần AI xử lý" };
        private readonly TextBox outputBox = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true, AccessibleName = "Kết quả từ AI" };
        private readonly FlatButton runBtn = new FlatButton("Xử lý AI", true, "\uE734");
        private readonly FlatButton pasteRunBtn = new FlatButton("Dán & Xử lý", false, "\uE77F");
        private readonly FlatButton copyBtn = new FlatButton("Sao chép", false, "\uE8C8");
        private readonly FlatButton configBtn = new FlatButton("Cài đặt AI", false, "\uE713");
        private readonly Label statusLbl = new Label { AutoSize = true };
        private bool busy;

        public AiTab(Core core)
        {
            this.core = core;
            Dock = DockStyle.Fill;
            Theme.Track(this, Role.Surface);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                Padding = new Padding(Theme.Px(14), Theme.Px(10), Theme.Px(14), Theme.Px(8)),
                Margin = Padding.Empty
            };
            Theme.Track(layout, Role.Surface);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(38)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Hàng 1: Chọn tác vụ AI + nút Cài đặt AI.
            var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            Theme.Track(top, Role.Surface);
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var taskLbl = new Label { Text = "Tác vụ:", AutoSize = true, Margin = new Padding(0, Theme.Px(6), Theme.Px(8), 0) };
            Theme.Track(taskLbl, Role.Muted);
            taskBox.Items.AddRange(AiService.Tasks);
            taskBox.SelectedIndex = 0;
            Theme.StyleCombo(taskBox);
            taskBox.Dock = DockStyle.Fill;
            taskBox.Margin = new Padding(0, Theme.Px(2), Theme.Px(8), Theme.Px(2));
            configBtn.Margin = Padding.Empty;
            top.Controls.Add(taskLbl, 0, 0);
            top.Controls.Add(taskBox, 1, 0);
            top.Controls.Add(configBtn, 2, 0);
            layout.Controls.Add(top, 0, 0);

            Theme.StyleInput(inputBox);
            Theme.StyleInput(outputBox);
            inputBox.Dock = outputBox.Dock = DockStyle.Fill;
            inputBox.Font = outputBox.Font = Theme.Font(9.5f);
            layout.Controls.Add(WrapBox("Văn bản gốc / Yêu cầu", inputBox), 0, 1);
            layout.Controls.Add(WrapBox("Kết quả AI", outputBox), 0, 2);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
            Theme.Track(bar, Role.Surface);
            Theme.Track(statusLbl, Role.Muted);
            statusLbl.Margin = new Padding(Theme.Px(6), Theme.Px(8), 0, 0);
            bar.Controls.AddRange(new Control[] { runBtn, pasteRunBtn, copyBtn, statusLbl });
            layout.Controls.Add(bar, 0, 3);

            runBtn.Click += async (sender, args) => await ExecuteAi();
            pasteRunBtn.Click += async (sender, args) =>
            {
                try
                {
                    if (Clipboard.ContainsText()) inputBox.Text = Clipboard.GetText();
                }
                catch (Exception) { }
                await ExecuteAi();
            };
            copyBtn.Click += (sender, args) =>
            {
                if (outputBox.Text.Length == 0) return;
                try { Clipboard.SetDataObject(outputBox.Text, true, 5, 100); statusLbl.Text = "✓ Đã sao chép"; }
                catch (Exception) { statusLbl.Text = "Clipboard bận"; }
            };
            configBtn.Click += (sender, args) =>
            {
                using (var dialog = new AiConfigDialog(core)) dialog.ShowDialog(FindForm());
                UpdateStatus();
            };

            Controls.Add(layout);
            UpdateStatus();
        }

        private static Control WrapBox(string title, TextBox box)
        {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 2, 0, 3) };
            Theme.Track(panel, Role.Surface);
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var lbl = new Label { Text = title, AutoSize = true, Font = Theme.Font(8.5f), Margin = new Padding(0, 0, 0, 2) };
            Theme.Track(lbl, Role.Muted);
            var border = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = Padding.Empty };
            Theme.Track(border, Role.Line);
            border.Controls.Add(box);
            panel.Controls.Add(lbl, 0, 0);
            panel.Controls.Add(border, 0, 1);
            return panel;
        }

        private void UpdateStatus()
        {
            int p = core.Settings.AiProvider;
            bool hasKey = !String.IsNullOrWhiteSpace(core.Settings.AiApiKey);
            statusLbl.Text = p == 0 ? "Cục bộ" :
                p == 3 ? "Ollama · " + core.Settings.AiModel :
                hasKey ? AiService.Providers[p] + " · " + core.Settings.AiModel : "Chưa có API key (dùng cục bộ)";
        }

        private async Task ExecuteAi()
        {
            if (busy) return;
            if (String.IsNullOrWhiteSpace(inputBox.Text)) { statusLbl.Text = "Hãy nhập hoặc dán văn bản."; return; }
            busy = true;
            runBtn.Enabled = pasteRunBtn.Enabled = false;
            statusLbl.Text = "Đang xử lý…";
            try
            {
                string result = await AiService.RunAsync(core.Settings, taskBox.SelectedIndex, inputBox.Text);
                if (!IsDisposed)
                {
                    outputBox.Text = result.Replace("\r\n", "\n").Replace("\n", "\r\n");
                    statusLbl.Text = "✓ Hoàn tất";
                }
            }
            catch (Exception error)
            {
                if (!IsDisposed) statusLbl.Text = error.Message;
            }
            finally
            {
                busy = false;
                if (!IsDisposed) runBtn.Enabled = pasteRunBtn.Enabled = true;
            }
        }
    }

    // Hộp thoại cấu hình nhà cung cấp AI (Cục bộ / Gemini / OpenAI / Ollama).
    internal sealed class AiConfigDialog : Form
    {
        public AiConfigDialog(Core core)
        {
            Text = "Cài đặt Trợ lý AI";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9.5f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(490, 310);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var s = core.Settings;
            var provider = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top };
            provider.Items.AddRange(AiService.Providers);
            Theme.StyleCombo(provider);
            provider.SelectedIndex = Math.Max(0, Math.Min(AiService.Providers.Length - 1, s.AiProvider));

            var model = new TextBox { Text = s.AiModel ?? "", Dock = DockStyle.Top };
            var endpoint = new TextBox { Text = s.AiEndpoint ?? "", Dock = DockStyle.Top };
            var apiKey = new TextBox { Text = s.AiApiKey ?? "", Dock = DockStyle.Top, UseSystemPasswordChar = true };
            Theme.StyleInput(model);
            Theme.StyleInput(endpoint);
            Theme.StyleInput(apiKey);

            provider.SelectedIndexChanged += (sender, args) =>
            {
                if (provider.SelectedIndex == 1 && String.IsNullOrWhiteSpace(model.Text)) model.Text = "gemini-2.5-flash";
                else if (provider.SelectedIndex == 2 && String.IsNullOrWhiteSpace(model.Text)) model.Text = "gpt-4o-mini";
                else if (provider.SelectedIndex == 3 && String.IsNullOrWhiteSpace(model.Text)) model.Text = "llama3.2";
                endpoint.Enabled = provider.SelectedIndex == 2 || provider.SelectedIndex == 3;
                apiKey.Enabled = provider.SelectedIndex == 1 || provider.SelectedIndex == 2;
                model.Enabled = provider.SelectedIndex != 0;
            };
            endpoint.Enabled = provider.SelectedIndex == 2 || provider.SelectedIndex == 3;
            apiKey.Enabled = provider.SelectedIndex == 1 || provider.SelectedIndex == 2;
            model.Enabled = provider.SelectedIndex != 0;

            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(16, 12, 16, 6) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 8; i++) body.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            body.Controls.Add(Lbl("Nhà cung cấp"), 0, 0);
            body.Controls.Add(provider, 0, 1);
            body.Controls.Add(Lbl("Tên mô hình (ví dụ: gemini-2.5-flash, gpt-4o-mini, llama3.2)"), 0, 2);
            body.Controls.Add(Wrap(model), 0, 3);
            body.Controls.Add(Lbl("Địa chỉ API (để trống để dùng mặc định)"), 0, 4);
            body.Controls.Add(Wrap(endpoint), 0, 5);
            body.Controls.Add(Lbl("API Key (lưu cục bộ trên máy này)"), 0, 6);
            body.Controls.Add(Wrap(apiKey), 0, 7);

            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 6, 12, 6) };
            var ok = new FlatButton("Lưu", true) { DialogResult = DialogResult.OK };
            var cancel = new FlatButton("Hủy", false) { DialogResult = DialogResult.Cancel };
            ok.Click += (sender, args) =>
            {
                s.AiProvider = provider.SelectedIndex;
                s.AiModel = model.Text.Trim();
                s.AiEndpoint = endpoint.Text.Trim();
                s.AiApiKey = apiKey.Text.Trim();
                core.Save();
            };
            footer.Controls.AddRange(new Control[] { ok, cancel });
            Controls.Add(body);
            Controls.Add(footer);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static Label Lbl(string text)
        {
            var l = new Label { Text = text, AutoSize = true, Margin = new Padding(0, 6, 0, 2) };
            Theme.Track(l, Role.Muted);
            return l;
        }

        private static Panel Wrap(TextBox box)
        {
            var p = new Panel { Dock = DockStyle.Top, Height = Theme.Px(28), Padding = new Padding(4, 3, 4, 3) };
            Theme.Track(p, Role.Input);
            p.Controls.Add(box);
            return p;
        }
    }
}
