using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace ICTCKey
{
    internal sealed class ReviewPanel : UserControl
    {
        private readonly TextBox draft = new TextBox
        {
            Multiline = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical,
            HideSelection = false, MaxLength = 60000, AccessibleName = "Nội dung cần rà soát"
        };
        private readonly ListView results = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
            HideSelection = false, AccessibleName = "Danh sách gợi ý rà soát"
        };
        private readonly TextBox detail = new TextBox
        {
            ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill, AccessibleName = "Chi tiết gợi ý"
        };
        private readonly Label status = MainWindow.Caption("");
        private readonly Button apply  = MainWindow.ButtonFor("Áp dụng gợi ý", true);
        private readonly Button applyAll = MainWindow.ButtonFor("Áp dụng tất cả");
        private readonly Button review = MainWindow.ButtonFor("Kiểm tra", true);
        private readonly Button copy   = MainWindow.ButtonFor("Sao chép văn bản");
        private readonly Button clear  = MainWindow.ButtonFor("Xóa");
        private readonly Button export_ = MainWindow.ButtonFor("Xuất báo cáo");
        private readonly StatsBar statsBar = new StatsBar();
        private System.Collections.Generic.List<TextSuggestion> lastSuggestions = new System.Collections.Generic.List<TextSuggestion>();
        private readonly System.Windows.Forms.Timer spinnerTimer = new System.Windows.Forms.Timer { Interval = 200 };
        private int spinnerStep;

        public ReviewPanel()
        {
            Dock = DockStyle.Fill;
            Theme.StyleInput(draft);
            Theme.StyleInput(detail);
            Theme.StyleList(results);
            draft.Font  = Theme.Font(10.5f);
            detail.Font = Theme.Font(9.5f);

            // ---- outer layout: topbar | split | status ----
            var page = MainWindow.Rows(0, -1, 0);
            page.Padding = new Padding(0, 2, 0, 0);
            Theme.Track(page, Role.Page);
            Theme.Track(this, Role.Page);

            // Action bar
            page.Controls.Add(MainWindow.Bar(review, copy, clear, export_), 0, 0);

            // Split: editor trái | gợi ý phải
            var split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Theme.Track(split, Role.Page);

            // Cột trái: label + editor trong SurfaceBox
            var leftBox = new SurfaceBox { Dock = DockStyle.Fill, Padding = new Padding(12) };
            Theme.Track(leftBox, Role.Surface);
            var leftLayout = MainWindow.Rows(0, -1);
            Theme.Track(leftLayout, Role.Surface);
            leftLayout.Padding = Padding.Empty;
            var edLabel = MainWindow.Caption("Dán hoặc nhập văn bản cần rà soát");
            edLabel.Margin = new Padding(0, 0, 0, 6);
            Theme.Track(edLabel, Role.Muted);
            leftLayout.Controls.Add(edLabel, 0, 0);
            leftLayout.Controls.Add(draft, 0, 1);
            leftBox.Controls.Add(leftLayout);
            split.Controls.Add(leftBox, 0, 0);

            // Cột phải: label + list + stats + detail + apply
            var rightLayout = MainWindow.Rows(0, -1, 50, 80, 0);
            rightLayout.Padding = new Padding(10, 0, 0, 0);
            Theme.Track(rightLayout, Role.Page);

            var suggLabel = MainWindow.Caption("Gợi ý rà soát");
            suggLabel.Margin = new Padding(0, 0, 0, 4);
            Theme.Track(suggLabel, Role.Muted);
            rightLayout.Controls.Add(suggLabel, 0, 0);

            results.Columns.Add("Loại",  110);
            results.Columns.Add("Nội dung", 260);
            results.Resize += (sender, args) =>
                results.Columns[1].Width = Math.Max(100, results.ClientSize.Width - results.Columns[0].Width - 20);
            var resultsBox = new SurfaceBox { Dock = DockStyle.Fill };
            Theme.Track(resultsBox, Role.Surface);
            resultsBox.Controls.Add(results);
            rightLayout.Controls.Add(resultsBox, 0, 1);

            // Bar chart thống kê
            statsBar.Dock = DockStyle.Fill;
            statsBar.Margin = new Padding(0, 4, 0, 4);
            rightLayout.Controls.Add(statsBar, 0, 2);

            var detailBox = new SurfaceBox { Dock = DockStyle.Fill, Padding = new Padding(2) };
            Theme.Track(detailBox, Role.Surface);
            detailBox.Controls.Add(detail);
            rightLayout.Controls.Add(detailBox, 0, 3);

            rightLayout.Controls.Add(MainWindow.Bar(apply, applyAll), 0, 4);
            split.Controls.Add(rightLayout, 1, 0);
            page.Controls.Add(split, 0, 1);

            // Status
            Theme.Track(status, Role.Muted);
            status.Margin = new Padding(2, 6, 0, 0);
            page.Controls.Add(status, 0, 2);
            Controls.Add(page);

            // Events
            review.Click += (sender, args) => ReviewDraft();
            copy.Click   += (sender, args) => CopyDraft();
            clear.Click  += (sender, args) => { draft.Clear(); ResetResults(); };
            apply.Click  += (sender, args) => ApplySuggestion();
            applyAll.Click += (sender, args) => ApplyAll();
            spinnerTimer.Tick += (sender, args) => {
                spinnerStep = (spinnerStep + 1) % 4;
                string[] dots = { "Đang kiểm tra.", "Đang kiểm tra..", "Đang kiểm tra...", "Đang kiểm tra.." };
                status.Text = dots[spinnerStep];
            };
            Disposed += (sender, args) => spinnerTimer.Dispose();
            export_.Click += (sender, args) => ExportReport();
            draft.TextChanged += (sender, args) => ResetResults();
            results.SelectedIndexChanged += (sender, args) => ShowSuggestion();
            ResetResults();
        }

        private TextSuggestion SelectedSuggestion()
        {
            return results.SelectedItems.Count == 0 ? null : (TextSuggestion)results.SelectedItems[0].Tag;
        }

        private void ResetResults()
        {
            results.Items.Clear();
            lastSuggestions = new System.Collections.Generic.List<TextSuggestion>();
            statsBar.SetData(lastSuggestions);
            ShowSuggestion();
            bool hasText = !String.IsNullOrWhiteSpace(draft.Text);
            copy.Enabled = review.Enabled = hasText;
            clear.Enabled = hasText;
            export_.Enabled = false;
            applyAll.Enabled = false;
            status.Text = hasText ? "Bấm Kiểm tra để rà soát nội dung." : "";
        }

        private void ReviewDraft()
        {
            // Spinner: bật cho văn bản > 500 ký tự
            bool heavy = draft.Text.Length > 500;
            if (heavy) { spinnerStep = 0; spinnerTimer.Start(); review.Enabled = false; }
            var suggestions = Proofreader.Review(draft.Text);
            spinnerTimer.Stop();
            review.Enabled = !String.IsNullOrWhiteSpace(draft.Text);
            results.BeginUpdate();
            results.Items.Clear();
            foreach (var item in suggestions)
            {
                string label = item.Group == "Dấu câu" || item.Group == "Khoảng trắng"
                    ? item.Reason : item.Original + " → " + item.Replacement;
                var lv = new ListViewItem(new[] { item.Group, label }) { Tag = item };
                switch (item.Group)
                {
                    case "Chính tả":
                        lv.ForeColor = Theme.Dark ? Color.FromArgb(255, 120, 120) : Color.FromArgb(180, 30, 30); break;
                    case "Diễn đạt":
                        lv.ForeColor = Theme.Dark ? Color.FromArgb(100, 180, 255) : Color.FromArgb(0, 80, 180); break;
                    case "Từ lặp":
                        lv.ForeColor = Theme.Dark ? Color.FromArgb(255, 190, 80) : Color.FromArgb(140, 90, 0); break;
                    case "Dấu câu": case "Khoảng trắng":
                        lv.ForeColor = Theme.Dark ? Color.FromArgb(140, 200, 140) : Color.FromArgb(30, 120, 50); break;
                    case "Viết tắt":
                        lv.ForeColor = Theme.Dark ? Color.FromArgb(200, 160, 255) : Color.FromArgb(100, 30, 180); break;
                }
                results.Items.Add(lv);
            }
            if (results.Items.Count > 0) results.Items[0].Selected = true;
            results.EndUpdate();
            statsBar.SetData(suggestions);
            ShowSuggestion();
            lastSuggestions = suggestions;
            status.Text = suggestions.Count > 0
                ? String.Format("Có {0} gợi ý. Chọn từng mục để xem và áp dụng.", suggestions.Count)
                : "Không phát hiện vấn đề.";
            export_.Enabled = suggestions.Count > 0;
            applyAll.Enabled = suggestions.Count > 0;
        }

        private void ShowSuggestion()
        {
            var item = SelectedSuggestion();
            apply.Enabled = item != null;
            detail.Text = item == null ? "" : item.Group == "Dấu câu" ? item.Reason
                : item.Original + " → " + item.Replacement + "\r\n" + item.Reason;
            if (item == null) return;
            draft.Select(item.Start, item.Original.Length);
            draft.ScrollToCaret();
        }

        private void ApplySuggestion()
        {
            var item = SelectedSuggestion();
            if (item == null) return;
            draft.Text = item.Apply(draft.Text);
            ReviewDraft();
        }

        private void ApplyAll()
        {
            if (lastSuggestions == null || lastSuggestions.Count == 0) return;
            // Áp dụng từ cuối về đầu để offset không bị dịch
            var sorted = new System.Collections.Generic.List<TextSuggestion>(lastSuggestions);
            sorted.Sort((a, b) => b.Start.CompareTo(a.Start));
            string text = draft.Text;
            int applied = 0;
            foreach (var s in sorted)
            {
                if (s.Start >= 0 && s.Start + s.Original.Length <= text.Length)
                {
                    text = text.Substring(0, s.Start) + s.Replacement + text.Substring(s.Start + s.Original.Length);
                    applied++;
                }
            }
            draft.Text = text;
            ReviewDraft();
            status.Text = String.Format("Đã áp dụng {0} gợi ý.", applied);
        }

        private void ExportReport()
        {
            if (lastSuggestions == null || lastSuggestions.Count == 0)
            {
                status.Text = "Chưa có gợi ý. Bấm Kiểm tra trước.";
                return;
            }
            using (var dlg = new SaveFileDialog
            {
                Filter = "Văn bản (*.txt)|*.txt|CSV (*.csv)|*.csv",
                DefaultExt = "txt",
                FileName = "bao-cao-ra-soat"
            })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                bool csv = dlg.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase);
                try
                {
                    using (var w = new System.IO.StreamWriter(dlg.FileName, false, System.Text.Encoding.UTF8))
                    {
                        if (csv)
                        {
                            w.WriteLine("STT,Nhóm,Gốc,Thay thế,Lý do");
                            int n = 1;
                            foreach (var s in lastSuggestions)
                                w.WriteLine(String.Format("{0},{1},{2},{3},{4}", n++,
                                    CsvCell(s.Group), CsvCell(s.Original), CsvCell(s.Replacement), CsvCell(s.Reason)));
                        }
                        else
                        {
                            w.WriteLine("BÁO CÁO RÀ SOÁT VĂN BẢN");
                            w.WriteLine("Tổng: " + lastSuggestions.Count + " gợi ý");
                            w.WriteLine();
                            int n = 1;
                            foreach (var s in lastSuggestions)
                            {
                                string arrow = s.Group == "Dấu câu" || s.Group == "Khoảng trắng"
                                    ? s.Reason
                                    : "\"" + s.Original + "\"  →  \"" + s.Replacement + "\"";
                                w.WriteLine(String.Format("{0}. [{1}] {2}", n++, s.Group, arrow));
                                if (s.Group != "Dấu câu" && s.Group != "Khoảng trắng")
                                    w.WriteLine("   " + s.Reason);
                                w.WriteLine();
                            }
                        }
                    }
                    status.Text = String.Format("Đã xuất {0} gợi ý ra tệp.", lastSuggestions.Count);
                }
                catch (Exception ex)
                {
                    status.Text = "Lỗi ghi tệp: " + ex.Message;
                }
            }
        }

        private static string CsvCell(string s)
        {
            if (s == null) return "";
            if (s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0)
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        private void CopyDraft()
        {
            try
            {
                Clipboard.SetDataObject(draft.Text, true, 5, 100);
                status.Text = "Đã sao chép văn bản.";
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                status.Text = "Clipboard đang bận.";
            }
        }
    }

    // Bar chart nhỏ hiển thị số lỗi theo nhóm sau khi Kiểm tra.
    internal sealed class StatsBar : Control
    {
        private static readonly string[] Groups = { "Chính tả", "Diễn đạt", "Từ lặp", "Viết tắt", "Dấu câu", "Khoảng trắng" };
        private static readonly Color[] GroupColors =
        {
            Color.FromArgb(220, 60, 60),   // đỏ - Chính tả
            Color.FromArgb(50, 120, 220),  // xanh dương - Diễn đạt
            Color.FromArgb(210, 140, 20),  // vàng - Từ lặp
            Color.FromArgb(130, 60, 200),  // tím - Viết tắt
            Color.FromArgb(50, 160, 80),   // xanh lá - Dấu câu
            Color.FromArgb(100, 160, 180), // xanh cyan - Khoảng trắng
        };
        private int[] counts = new int[Groups.Length];
        private int total;

        public StatsBar() { DoubleBuffered = true; Theme.Changed += (s, e) => Invalidate(); }

        public void SetData(System.Collections.Generic.List<TextSuggestion> suggestions)
        {
            counts = new int[Groups.Length];
            total = suggestions.Count;
            foreach (var s in suggestions)
            {
                int idx = Array.IndexOf(Groups, s.Group);
                if (idx >= 0) counts[idx]++;
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Page);
            if (total == 0) return;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int barH = Math.Min(12, (Height - 4) / 2);
            int y = (Height - barH) / 2;
            int maxW = Width - 4;
            int x = 2;
            // Vẽ từng segment theo tỷ lệ
            for (int i = 0; i < Groups.Length; i++)
            {
                if (counts[i] == 0) continue;
                int w = Math.Max(2, (int)((double)counts[i] / total * maxW));
                using (var path = Theme.Round(new Rectangle(x, y, w - 1, barH), 3))
                using (var br = new SolidBrush(GroupColors[i]))
                    g.FillPath(br, path);
                x += w;
            }
            // Legend nhỏ bên dưới
            int lx = 2, ly = y + barH + 4;
            using (var font = Theme.Font(8f))
            {
                for (int i = 0; i < Groups.Length; i++)
                {
                    if (counts[i] == 0) continue;
                    string label = Groups[i].Substring(0, Math.Min(5, Groups[i].Length)) + " " + counts[i];
                    int lw = TextRenderer.MeasureText(label, font).Width + 14;
                    if (lx + lw > Width) break;
                    g.FillRectangle(new SolidBrush(GroupColors[i]), lx, ly + 2, 8, 8);
                    TextRenderer.DrawText(g, label, font, new Point(lx + 10, ly), Theme.Ink);
                    lx += lw + 6;
                }
            }
        }
    }

    // Panel Surface bo tròn 7px với border — dùng cho card editor/list.
    // Border được tạo bằng cách đặt BackColor = border color và Padding = 1px,
    // child fill chiếm hết phần trong, lộ ra 1px viền màu.
    internal sealed class SurfaceBox : Panel
    {
        public SurfaceBox()
        {
            DoubleBuffered = true;
            Padding = new Padding(1);
            EventHandler refresh = (sender, e) => { UpdateColors(); ApplyRegion(); Invalidate(); };
            Theme.Changed += refresh;
            Disposed += (sender, e) => Theme.Changed -= refresh;
            UpdateColors();
        }

        private void UpdateColors()
        {
            // BackColor hiện ra 1px viền, ForeColor không dùng
            BackColor = Theme.Dark ? Color.FromArgb(70, 70, 82) : Color.FromArgb(204, 208, 218);
            foreach (Control c in Controls) c.BackColor = Theme.Surface;
        }

        private void ApplyRegion()
        {
            if (Width > 2 && Height > 2)
                Region = new Region(Theme.Round(new Rectangle(0, 0, Width, Height), 7));
        }

        protected override void OnResize(EventArgs e)   { base.OnResize(e); ApplyRegion(); }
        protected override void OnControlAdded(ControlEventArgs e)
        {
            e.Control.BackColor = Theme.Surface;
            base.OnControlAdded(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Vẽ nền cha ở góc ngoài Region (1px ring)
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Theme.Page);
        }
    }
}
