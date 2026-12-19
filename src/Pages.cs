using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ICTCKey
{
    // Trạng thái dùng chung: cài đặt, bộ gõ, và các sự kiện để các trang cập nhật theo nhau.
    internal sealed class Core : IDisposable
    {
        private static readonly Regex MacroKey = new Regex("^[A-Za-z][A-Za-z0-9]{0,31}$");
        public readonly InputSettings Settings = InputSettings.Load();
        public readonly InputHook Hook;
        public string LastError = "";

        public event EventHandler StateChanged;
        public event EventHandler SettingsReplaced;
        public event EventHandler MacrosChanged;
        public event EventHandler MessageChanged;

        public Core(bool preview)
        {
            Hook = new InputHook(Settings);
            Hook.ModeChanged += (sender, args) => Raise(StateChanged);
            Hook.UserModeChanged += (sender, args) => Save();
            if (Settings.EngineOn && !preview)
            {
                try { Hook.Start(); }
                catch (Exception error) { Say(error.Message); }
            }
        }

        public bool Running { get { return Hook.Running; } }

        private void Raise(EventHandler handler)
        {
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public void Say(string message)
        {
            LastError = message ?? "";
            Raise(MessageChanged);
        }

        public bool Save()
        {
            try { Settings.Save(); return true; }
            catch (Exception error) { Say(error.Message); return false; }
        }

        public void Apply()
        {
            Save();
            Hook.Reload();
            Raise(StateChanged);
        }

        public void SetPower(bool on)
        {
            try
            {
                if (on) Hook.Start(); else Hook.Stop();
                Settings.EngineOn = Hook.Running;
                Save();
                Say("");
            }
            catch (Exception error) { Say(error.Message); }
            Raise(StateChanged);
        }

        public void SetMacro(string key, string body, string replacing)
        {
            if (!MacroKey.IsMatch(key ?? ""))
                throw new ArgumentException("Mã gõ tắt cần bắt đầu bằng chữ, dài tối đa 32 ký tự và chỉ gồm chữ cái không dấu hoặc số.");
            if (String.IsNullOrEmpty(body)) throw new ArgumentException("Nội dung thay thế đang trống.");
            if (Encoding.UTF8.GetByteCount(body) > 20480) throw new ArgumentException("Nội dung gõ tắt vượt giới hạn 20 KB.");
            if (key != replacing && Settings.Macros.ContainsKey(key))
                throw new InvalidDataException("Mã “" + key + "” đã có trong bảng gõ tắt.");
            if (replacing == null && Settings.Macros.Count >= 2000) throw new InvalidDataException("Bảng gõ tắt đã đạt giới hạn 2000 mục.");
            if (replacing != null) Settings.Macros.Remove(replacing);
            Settings.Macros[key] = body;
            Settings.MacroEnabled = true;
            Save();
            Raise(MacrosChanged);
            Raise(SettingsReplaced);
        }

        public void AddMacro(string key, string body) { SetMacro(key, body, null); }

        public void RemoveMacro(string key)
        {
            Settings.Macros.Remove(key);
            Save();
            Raise(MacrosChanged);
        }

        public int ImportMacros(Dictionary<string, string> incoming, out int skipped)
        {
            int added = 0;
            skipped = 0;
            foreach (var pair in incoming)
            {
                if (pair.Value == null || !MacroKey.IsMatch(pair.Key) || Settings.Macros.ContainsKey(pair.Key) ||
                    Settings.Macros.Count >= 2000 || Encoding.UTF8.GetByteCount(pair.Value) > 20480) { skipped++; continue; }
                Settings.Macros[pair.Key] = pair.Value;
                added++;
            }
            Save();
            Raise(MacrosChanged);
            return added;
        }

        // Chép cài đặt từ nguồn khác (nhập tệp hoặc đặt lại mặc định).
        public void Replace(InputSettings source, bool keepMacros)
        {
            foreach (var property in typeof(InputSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanWrite) continue;
                if (keepMacros && (property.Name == "Macros" || property.Name == "AppModes")) continue;
                property.SetValue(Settings, property.GetValue(source, null), null);
            }
            Settings.EngineOn = Hook.Running;
            Save();
            try { InputSettings.RunAtStartup = InputSettings.RunAtStartup; } catch (Exception) { }
            Hook.Reload();
            Theme.SetMode(Settings.ThemeMode);
            Raise(SettingsReplaced);
            Raise(MacrosChanged);
            Raise(StateChanged);
        }

        public void Dispose() { Hook.Dispose(); }
    }

    // Gắn điều khiển với một thuộc tính cài đặt; tự lưu khi người dùng đổi.
    internal sealed class Binder
    {
        private readonly Core core;
        private readonly List<Action> loaders = new List<Action>();
        private bool loading;

        public Binder(Core core)
        {
            this.core = core;
            core.SettingsReplaced += (sender, args) => Load();
        }

        public void Load()
        {
            loading = true;
            foreach (var loader in loaders) loader();
            loading = false;
        }

        public FlatToggle Toggle(Func<bool> get, Action<bool> set, Action after = null)
        {
            var toggle = new FlatToggle();
            loaders.Add(() => toggle.Checked = get());
            toggle.CheckedChanged += (sender, args) =>
            {
                if (loading) return;
                set(toggle.Checked);
                core.Apply();
                if (after != null) after();
            };
            toggle.Checked = get();
            return toggle;
        }

        public ComboBox Combo(string[] items, Func<int> get, Action<int> set, Action after = null)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            box.Items.AddRange(items);
            Theme.StyleCombo(box);
            loaders.Add(() => box.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, get())));
            box.SelectedIndexChanged += (sender, args) =>
            {
                if (loading || box.SelectedIndex < 0) return;
                set(box.SelectedIndex);
                core.Apply();
                if (after != null) after();
            };
            box.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, get()));
            return box;
        }

        public void OnLoad(Action action) { loaders.Add(action); }
        public bool Loading { get { return loading; } }
    }

    internal abstract class Page : SettingsPage
    {
        protected readonly Core core;
        protected readonly Binder bind;

        protected Page(Core core, string title)
        {
            this.core = core;
            bind = new Binder(core);
            var heading = new Label { Text = title, AutoSize = true, Font = Theme.Font(20, FontStyle.Bold),
                Margin = new Padding(2, 0, 0, 12) };
            Theme.Track(heading, Role.Ink);
            AddRow(heading);
        }

        protected static string Messages(Exception error) { return error.Message; }

        protected void Warn(IWin32Window owner, Exception error)
        {
            MessageBox.Show(owner, error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        protected static FlowLayoutPanel Flow(params Control[] controls)
        {
            var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true, Margin = Padding.Empty, Dock = DockStyle.Top };
            Theme.Track(flow, Role.Surface);
            flow.Controls.AddRange(controls);
            return flow;
        }

        // Khối chứa điều khiển trên nền thẻ, có đệm 16 px.
        protected static Panel Card(Control inner, int height)
        {
            var panel = new Panel { Dock = DockStyle.Top, Height = (int)Math.Round(height * Theme.Scale),
                Padding = new Padding(1), Margin = new Padding(0, 0, 0, 6) };
            Theme.Track(panel, Role.Line);
            inner.Dock = DockStyle.Fill;
            panel.Controls.Add(inner);
            return panel;
        }
    }

    internal static class Keys2
    {
        public static readonly string[] Names;
        public static readonly int[] Codes;

        static Keys2()
        {
            var names = new List<string> { "Không dùng phím", "Space" };
            var codes = new List<int> { 0, 0x20 };
            for (char c = 'A'; c <= 'Z'; c++) { names.Add(c.ToString()); codes.Add(c); }
            for (char c = '0'; c <= '9'; c++) { names.Add(c.ToString()); codes.Add(c); }
            for (int i = 1; i <= 12; i++) { names.Add("F" + i); codes.Add(0x6F + i); }
            Names = names.ToArray();
            Codes = codes.ToArray();
        }

        public static int IndexOf(int code) { int i = Array.IndexOf(Codes, code); return i < 0 ? 0 : i; }
    }

    internal sealed class TypingPage : Page
    {
        public TypingPage(Core core) : base(core, "Gõ phím")
        {
            var s = core.Settings;
            Section("Đặt dấu");
            Row("Đặt dấu kiểu mới", "Đặt dấu kiểu mới, ví dụ hoà, thuý, thay cho hòa, thúy.",
                bind.Toggle(() => s.ModernTone, v => s.ModernTone = v));
            Row("Đặt dấu tự do", "Đặt dấu thanh vào vị trí nguyên âm cuối cùng có dấu phụ. Ví dụ oà, úy thay cho òa, úy.",
                bind.Toggle(() => s.FreeTone, v => s.FreeTone = v));
            Row("Gõ nhanh (Quick Telex)", "Chỉ với Telex: cc → ch, gg → gi, kk → kh, nn → ng, pp → ph, qq → qu, tt → th.",
                bind.Toggle(() => s.QuickTelex, v => s.QuickTelex = v));

            Section("Chính tả");
            Row("Tự viết hoa đầu câu", "Viết hoa chữ đầu tiên sau Enter và sau dấu . ! ? rồi dấu cách.",
                bind.Toggle(() => s.AutoCaps, v => s.AutoCaps = v));
            Row("Tự khôi phục phím với từ sai", "Khi từ không đúng cấu trúc âm tiết tiếng Việt, trả về đúng phím đã gõ lúc bấm dấu cách. Ví dụ windows.",
                bind.Toggle(() => s.SpellRestore, v => s.SpellRestore = v));
            Row("Cho phép f, j, w, z làm phụ âm", "Gõ f, j, w, z ở đầu từ như chữ thường thay vì dấu hoặc ư.",
                bind.Toggle(() => s.FreeLetters, v => s.FreeLetters = v));
            Row("Tắt tiếng Việt khi bàn phím không phải US", "Tạm không biến đổi phím nếu ứng dụng đang dùng bố cục bàn phím khác tiếng Anh Mỹ.",
                bind.Toggle(() => s.OffNonUs, v => s.OffNonUs = v));

            Section("Gõ thử");
            var test = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AccessibleName = "Ô gõ thử" };
            Theme.StyleInput(test);
            test.Font = Theme.Font(11);
            var holder = new Panel { Dock = DockStyle.Top, Height = (int)Math.Round(110 * Theme.Scale), Padding = new Padding(14),
                Margin = new Padding(0, 0, 0, 6) };
            Theme.Track(holder, Role.Surface);
            test.Dock = DockStyle.Fill;
            holder.Controls.Add(test);
            AddRow(holder);
            bind.Load();
        }
    }

    internal sealed class HotkeyPage : Page
    {
        private readonly FlatToggle[] switchMods = new FlatToggle[4];
        private readonly FlatToggle[] convertMods = new FlatToggle[4];

        public HotkeyPage(Core core) : base(core, "Phím tắt")
        {
            var s = core.Settings;
            Section("Chuyển Việt / Anh");
            Row("Phím bổ trợ", "Chọn tổ hợp Ctrl, Shift, Alt, Win. Nếu không chọn phím chính, nhấn rồi nhả các phím bổ trợ để chuyển.",
                Mods(switchMods, () => s.SwitchMods, v => s.SwitchMods = v), 370);
            Row("Phím chính", "Tuỳ chọn. Ví dụ Alt + Z hoặc Ctrl + Space.",
                bind.Combo(Keys2.Names, () => Keys2.IndexOf(s.SwitchKey), i => s.SwitchKey = Keys2.Codes[i]), 170);
            Row("Phát âm thanh khi chuyển", "Báo bằng âm thanh hệ thống mỗi lần đổi giữa tiếng Việt và tiếng Anh.",
                bind.Toggle(() => s.Beep, v => s.Beep = v));

            Section("Chuyển mã clipboard");
            Row("Bật phím tắt chuyển mã", "Biến đổi văn bản đang có trong clipboard theo kiểu chuyển chọn bên dưới rồi dán lại.",
                bind.Toggle(() => s.ConvertEnabled, v => s.ConvertEnabled = v));
            Row("Phím bổ trợ", "Mặc định Ctrl + Shift.",
                Mods(convertMods, () => s.ConvertMods, v => s.ConvertMods = v), 370);
            Row("Phím chính", "Mặc định F6.",
                bind.Combo(Keys2.Names, () => Keys2.IndexOf(s.ConvertKey), i => s.ConvertKey = Keys2.Codes[i]), 170);
            Row("Kiểu chuyển", "Áp dụng cho phím tắt và nút chuyển clipboard.",
                bind.Combo(TextConverter.Modes, () => s.ConvertMode, i => s.ConvertMode = i), 260);
            bind.Load();
        }

        private FlowLayoutPanel Mods(FlatToggle[] store, Func<int> get, Action<int> set)
        {
            string[] names = { "Ctrl", "Shift", "Alt", "Win" };
            var flow = new FlowLayoutPanel { AutoSize = false, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(flow, Role.Surface);
            for (int i = 0; i < 4; i++)
            {
                int bit = 1 << i;
                var toggle = new FlatToggle { FitText = true, Text = names[i], Margin = new Padding(0, 0, 8, 0) };
                toggle.Anchor = AnchorStyles.Left;
                store[i] = toggle;
                flow.Controls.Add(toggle);
                toggle.CheckedChanged += (sender, args) =>
                {
                    if (bind.Loading) return;
                    set(toggle.Checked ? get() | bit : get() & ~bit);
                    core.Apply();
                };
            }
            bind.OnLoad(() => { for (int i = 0; i < 4; i++) store[i].Checked = (get() & (1 << i)) != 0; });
            for (int i = 0; i < 4; i++) store[i].Checked = (get() & (1 << i)) != 0;
            return flow;
        }
    }

    internal sealed class MacroPage : Page
    {
        private readonly ListView list = new ListView { View = View.Details, MultiSelect = false, HideSelection = false,
            ShowItemToolTips = true, AccessibleName = "Danh sách gõ tắt" };
        private readonly FlatButton edit = new FlatButton("Sửa", false);
        private readonly FlatButton remove = new FlatButton("Xóa", false);
        private readonly FlatButton export = new FlatButton("Xuất JSON", false);
        private readonly Label feedback = new Label { AutoSize = true, Margin = new Padding(2, 6, 0, 0) };

        public MacroPage(Core core) : base(core, "Gõ tắt")
        {
            var s = core.Settings;
            Row("Bật gõ tắt", "Gõ mã rồi bấm dấu cách để thay bằng nội dung đã lưu. Hỗ trợ nhiều dòng.",
                bind.Toggle(() => s.MacroEnabled, v => s.MacroEnabled = v));
            Row("Vẫn gõ tắt khi tắt gõ tiếng Việt", "Mở rộng mã ngay cả khi đang ở chế độ tiếng Anh.",
                bind.Toggle(() => s.MacroInEnglish, v => s.MacroInEnglish = v));
            Section("Bảng gõ tắt");

            Theme.StyleList(list);
            list.Columns.Add("Mã gõ tắt", 160);
            list.Columns.Add("Nội dung", 400);
            list.ClientSizeChanged += (sender, args) =>
            {
                if (list.Columns.Count == 2) list.Columns[1].Width = Math.Max(120, list.ClientSize.Width - list.Columns[0].Width);
            };
            AddRow(Card(list, 260));
            var add = new FlatButton("Thêm", true);
            var import = new FlatButton("Nhập JSON", false);
            var bar = Flow(add, edit, remove, import, export);
            bar.Margin = new Padding(0, 4, 0, 0);
            Theme.Track(bar, Role.Page);
            AddRow(bar);
            Theme.Track(feedback, Role.Muted);
            AddRow(feedback);

            add.Click += (sender, args) => Run(() => Edit(null));
            edit.Click += (sender, args) => Run(() => Edit(Selected()));
            remove.Click += (sender, args) => Run(Delete);
            import.Click += (sender, args) => Run(Import);
            export.Click += (sender, args) => Run(Export);
            list.SelectedIndexChanged += (sender, args) => Buttons();
            list.DoubleClick += (sender, args) => Run(() => Edit(Selected()));
            core.MacrosChanged += (sender, args) => Fill();
            Fill();
            bind.Load();
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error) { Warn(this, error); }
        }

        private string Selected() { return list.SelectedItems.Count == 0 ? null : (string)list.SelectedItems[0].Tag; }

        private void Buttons()
        {
            edit.Enabled = remove.Enabled = Selected() != null;
            export.Enabled = core.Settings.Macros.Count > 0;
        }

        private void Fill()
        {
            string previous = Selected();
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var pair in core.Settings.Macros.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                string preview = pair.Value.Replace("\r\n", " ⏎ ").Replace("\n", " ⏎ ");
                var item = list.Items.Add(new ListViewItem(new[] { pair.Key, preview }) { Tag = pair.Key, ToolTipText = pair.Value });
                if (pair.Key == previous) item.Selected = true;
            }
            list.EndUpdate();
            feedback.Text = core.Settings.Macros.Count + " mục gõ tắt";
            Buttons();
        }

        private void Edit(string existing)
        {
            string body;
            if (existing == null || !core.Settings.Macros.TryGetValue(existing, out body)) body = "";
            using (var dialog = new FieldsDialog(existing == null ? "Thêm gõ tắt" : "Sửa gõ tắt", "Lưu",
                new[] { "Mã gõ tắt (chữ không dấu hoặc số)", "Nội dung thay thế" }, new[] { existing ?? "", body }, 1))
            {
                while (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        core.SetMacro(dialog.Value(0).Trim(), dialog.Value(1), existing);
                        feedback.Text = "Đã lưu gõ tắt “" + dialog.Value(0).Trim() + "”.";
                        break;
                    }
                    catch (Exception error) { Warn(this, error); }
                }
            }
        }

        private void Delete()
        {
            string key = Selected();
            if (key == null || MessageBox.Show(this, "Xóa gõ tắt “" + key + "”?", "ICTC Key", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            core.RemoveMacro(key);
        }

        private void Import()
        {
            using (var dialog = new OpenFileDialog { Filter = "Gõ tắt JSON (*.json)|*.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (new FileInfo(dialog.FileName).Length > 2 * 1024 * 1024) throw new InvalidDataException("Tệp vượt 2 MB.");
                var incoming = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .Deserialize<Dictionary<string, string>>(File.ReadAllText(dialog.FileName));
                int skipped;
                int added = core.ImportMacros(incoming, out skipped);
                feedback.Text = "Đã nhập " + added + " gõ tắt, bỏ qua " + skipped + " mục.";
            }
        }

        private void Export()
        {
            using (var dialog = new SaveFileDialog { Filter = "Gõ tắt JSON (*.json)|*.json", FileName = "ictc-key-go-tat.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .Serialize(core.Settings.Macros), new UTF8Encoding(false));
                feedback.Text = "Đã xuất gõ tắt.";
            }
        }
    }

    internal sealed class ProcessDialog : Form
    {
        private readonly ComboBox names = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Dock = DockStyle.Top };
        public string ProcessName { get { return names.Text.Trim(); } }

        public ProcessDialog()
        {
            Text = "Thêm ứng dụng";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(10);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(480, 150);
            var label = new Label { Text = "Chọn ứng dụng đang chạy hoặc nhập tên tệp (ví dụ notepad)", AutoSize = false,
                Dock = DockStyle.Top, Height = 34, ForeColor = Theme.Ink };
            names.AccessibleName = "Tên ứng dụng";
            foreach (string name in Process.GetProcesses().Where(p => SafeTitle(p).Length > 0)
                .Select(p => p.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                names.Items.Add(name);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8) };
            var ok = new FlatButton("Thêm", true) { DialogResult = DialogResult.OK };
            var cancel = new FlatButton("Hủy", false) { DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { ok, cancel });
            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 0) };
            body.Controls.Add(names);
            body.Controls.Add(label);
            Controls.Add(body);
            Controls.Add(buttons);
            Theme.StyleCombo(names);
            names.DrawMode = DrawMode.Normal;
            names.FlatStyle = FlatStyle.Standard;
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static string SafeTitle(Process process)
        {
            try { return process.MainWindowTitle ?? ""; }
            catch (Exception) { return ""; }
        }
    }

    internal sealed class AppsPage : Page
    {
        private readonly ListView excluded = new ListView { View = View.Details, MultiSelect = false, HideSelection = false,
            AccessibleName = "Ứng dụng tắt bộ gõ" };
        private readonly ListView remembered = new ListView { View = View.Details, MultiSelect = false, HideSelection = false,
            AccessibleName = "Chế độ đã nhớ theo ứng dụng" };
        private readonly FlatButton remove = new FlatButton("Xóa", false);
        private readonly FlatButton forget = new FlatButton("Xóa mục chọn", false);

        public AppsPage(Core core) : base(core, "Ứng dụng")
        {
            var s = core.Settings;
            Row("Nhớ chế độ theo ứng dụng", "Mỗi ứng dụng giữ riêng chế độ Việt hoặc Anh bạn chọn lần cuối.",
                bind.Toggle(() => s.SmartSwitch, v => s.SmartSwitch = v, FillRemembered));

            Section("Ứng dụng tắt bộ gõ");
            Theme.StyleList(excluded);
            excluded.Columns.Add("Tên tệp chương trình", 300);
            excluded.ClientSizeChanged += (sender, args) => { if (excluded.Columns.Count == 1) excluded.Columns[0].Width = Math.Max(120, excluded.ClientSize.Width); };
            AddRow(Card(excluded, 170));
            var add = new FlatButton("Thêm ứng dụng", true);
            var bar = Flow(add, remove);
            Theme.Track(bar, Role.Page);
            AddRow(bar);

            Section("Chế độ đã nhớ");
            Theme.StyleList(remembered);
            remembered.Columns.Add("Ứng dụng", 260);
            remembered.Columns.Add("Chế độ", 160);
            remembered.ClientSizeChanged += (sender, args) =>
            {
                if (remembered.Columns.Count == 2) remembered.Columns[1].Width = Math.Max(100, remembered.ClientSize.Width - remembered.Columns[0].Width);
            };
            AddRow(Card(remembered, 170));
            var clear = new FlatButton("Xóa tất cả", false);
            var bar2 = Flow(forget, clear);
            Theme.Track(bar2, Role.Page);
            AddRow(bar2);

            add.Click += (sender, args) => AddApp();
            remove.Click += (sender, args) => RemoveApp();
            excluded.SelectedIndexChanged += (sender, args) => Buttons();
            remembered.SelectedIndexChanged += (sender, args) => Buttons();
            forget.Click += (sender, args) =>
            {
                if (remembered.SelectedItems.Count == 0) return;
                s.AppModes.Remove((string)remembered.SelectedItems[0].Tag);
                core.Apply();
                FillRemembered();
            };
            clear.Click += (sender, args) => { s.AppModes.Clear(); core.Apply(); FillRemembered(); };
            core.SettingsReplaced += (sender, args) => { FillExcluded(); FillRemembered(); };
            FillExcluded();
            FillRemembered();
            bind.Load();
        }

        private List<string> Names()
        {
            return core.Settings.Excluded.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void Store(List<string> names)
        {
            core.Settings.Excluded = String.Join(", ", names);
            core.Apply();
            FillExcluded();
        }

        private void Buttons()
        {
            remove.Enabled = excluded.SelectedItems.Count > 0;
            forget.Enabled = remembered.SelectedItems.Count > 0;
        }

        private void FillExcluded()
        {
            excluded.Items.Clear();
            foreach (string name in Names()) excluded.Items.Add(new ListViewItem(name) { Tag = name });
            Buttons();
        }

        private void FillRemembered()
        {
            remembered.Items.Clear();
            foreach (var pair in core.Settings.AppModes.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                remembered.Items.Add(new ListViewItem(new[] { pair.Key, pair.Value ? "Tiếng Việt" : "Tiếng Anh" }) { Tag = pair.Key });
            Buttons();
        }

        private void AddApp()
        {
            using (var dialog = new ProcessDialog())
            {
                if (dialog.ShowDialog(this) != DialogResult.OK || dialog.ProcessName.Length == 0) return;
                string name = Path.GetFileNameWithoutExtension(dialog.ProcessName);
                var names = Names();
                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
                Store(names);
            }
        }

        private void RemoveApp()
        {
            if (excluded.SelectedItems.Count == 0) return;
            string name = (string)excluded.SelectedItems[0].Tag;
            Store(Names().Where(n => !String.Equals(n, name, StringComparison.OrdinalIgnoreCase)).ToList());
        }
    }

    internal sealed class ConvertPage : Page
    {
        private readonly TextBox source = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
            AccessibleName = "Văn bản cần chuyển" };
        private readonly TextBox result = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true,
            AccessibleName = "Kết quả chuyển" };
        private readonly Label status = new Label { AutoSize = true, Margin = new Padding(2, 6, 0, 0) };

        public ConvertPage(Core core) : base(core, "Chuyển mã")
        {
            var s = core.Settings;
            Row("Kiểu chuyển", "Dùng cho ô bên dưới, nút chuyển clipboard và phím tắt chuyển mã.",
                bind.Combo(TextConverter.Modes, () => s.ConvertMode, i => s.ConvertMode = i, Run), 280);
            Section("Văn bản");
            Theme.StyleInput(source);
            Theme.StyleInput(result);
            source.Font = result.Font = Theme.Font(10.5f);
            AddRow(Holder(source, 150));
            Section("Kết quả");
            AddRow(Holder(result, 150));
            var paste = new FlatButton("Dán từ clipboard", false);
            var copy = new FlatButton("Sao chép kết quả", true);
            var clip = new FlatButton("Chuyển nội dung clipboard", false);
            var bar = Flow(paste, copy, clip);
            Theme.Track(bar, Role.Page);
            bar.Margin = new Padding(0, 4, 0, 0);
            AddRow(bar);
            Theme.Track(status, Role.Muted);
            AddRow(status);

            source.TextChanged += (sender, args) => Run();
            paste.Click += (sender, args) =>
            {
                try { source.Text = Clipboard.GetText(); status.Text = "Đã dán từ clipboard."; }
                catch (Exception error) { Warn(this, error); }
            };
            copy.Click += (sender, args) =>
            {
                if (result.Text.Length == 0) return;
                try { Clipboard.SetDataObject(result.Text, true, 5, 100); status.Text = "Đã sao chép kết quả."; }
                catch (Exception error) { Warn(this, error); }
            };
            clip.Click += (sender, args) => status.Text = ConvertClipboard(core)
                ? "Đã chuyển nội dung clipboard." : "Clipboard không có văn bản.";
            bind.Load();
        }

        private static Panel Holder(TextBox box, int height)
        {
            var holder = new Panel { Dock = DockStyle.Top, Height = (int)Math.Round(height * Theme.Scale),
                Padding = new Padding(14), Margin = new Padding(0, 0, 0, 6) };
            Theme.Track(holder, Role.Surface);
            box.Dock = DockStyle.Fill;
            holder.Controls.Add(box);
            return holder;
        }

        private void Run()
        {
            result.Text = TextConverter.Convert(source.Text, core.Settings.ConvertMode).Replace("\r\n", "\n").Replace("\n", "\r\n");
        }

        public static bool ConvertClipboard(Core core)
        {
            try
            {
                if (!Clipboard.ContainsText()) return false;
                string text = TextConverter.Convert(Clipboard.GetText(), core.Settings.ConvertMode);
                Clipboard.SetDataObject(text, true, 5, 100);
                return true;
            }
            catch (System.Runtime.InteropServices.ExternalException) { return false; }
        }
    }

    internal sealed class SystemPage : Page
    {
        public SystemPage(Core core) : base(core, "Hệ thống")
        {
            var s = core.Settings;
            Section("Giao diện");
            Row("Chủ đề", "Sáng, tối hoặc theo cài đặt của Windows.",
                ThemePicker(), 300);
            Section("Khởi động");
            Row("Khởi động cùng Windows", "Tự mở ICTC Key khi đăng nhập Windows.",
                bind.Toggle(() => { try { return InputSettings.RunAtStartup; } catch (Exception) { return false; } },
                    v => { try { InputSettings.RunAtStartup = v; } catch (Exception error) { core.Say(error.Message); } }));
            Row("Mở thu nhỏ ở khay hệ thống", "Không hiện cửa sổ khi ICTC Key tự mở lúc khởi động.",
                bind.Toggle(() => s.StartMinimized, v => s.StartMinimized = v));
            Row("Đóng cửa sổ thì thu xuống khay", "Bấm nút đóng chỉ ẩn cửa sổ, bộ gõ vẫn chạy. Thoát hẳn bằng menu ở khay.",
                bind.Toggle(() => s.CloseToTray, v => s.CloseToTray = v));
            bind.Load();
        }

        private Segmented ThemePicker()
        {
            var picker = new Segmented("Hệ thống", "Sáng", "Tối") { SelectedIndex = core.Settings.ThemeMode };
            picker.SelectedChanged += (sender, args) =>
            {
                if (bind.Loading) return;
                core.Settings.ThemeMode = picker.SelectedIndex;
                core.Save();
                Theme.SetMode(core.Settings.ThemeMode);
            };
            bind.OnLoad(() => picker.SelectedIndex = core.Settings.ThemeMode);
            return picker;
        }
    }

    internal sealed class AboutPage : Page
    {
        public AboutPage(Core core) : base(core, "Thông tin")
        {
            Version version = Assembly.GetExecutingAssembly().GetName().Version;
            var title = new Label { Text = "ICTC Key " + version.Major + "." + version.Minor, AutoSize = true,
                Font = Theme.Font(14, FontStyle.Bold), Margin = new Padding(2, 0, 0, 2) };
            Theme.Track(title, Role.Ink);
            AddRow(title);
            var blurb = new Label { AutoSize = false, Height = (int)Math.Round(50 * Theme.Scale),
                Text = "Bộ gõ tiếng Việt tích hợp, mẫu văn bản, rà soát văn bản và liên kết ICTC. Chạy độc lập, không cần bộ gõ nào khác.",
                Margin = new Padding(2, 0, 0, 8) };
            Theme.Track(blurb, Role.Muted);
            AddRow(blurb);

            Section("Dữ liệu và cài đặt");
            var folder = new FlatButton("Mở thư mục dữ liệu", false);
            var export = new FlatButton("Xuất cài đặt", false);
            var import = new FlatButton("Nhập cài đặt", false);
            var reset = new FlatButton("Thiết lập mặc định", false);
            Row("Thư mục dữ liệu", Path.GetDirectoryName(InputSettings.FilePath), folder);
            Row("Sao lưu cài đặt", "Xuất hoặc nhập toàn bộ cài đặt bộ gõ và gõ tắt thành một tệp JSON.", Flow(export, import), 280);
            Row("Thiết lập mặc định", "Đưa mọi tuỳ chọn về mặc định. Danh sách gõ tắt và chế độ theo ứng dụng được giữ lại.", reset);

            folder.Click += (sender, args) =>
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(InputSettings.FilePath));
                    Process.Start(new ProcessStartInfo(Path.GetDirectoryName(InputSettings.FilePath)) { UseShellExecute = true });
                }
                catch (Exception error) { Warn(this, error); }
            };
            export.Click += (sender, args) =>
            {
                using (var dialog = new SaveFileDialog { Filter = "Cài đặt ICTC Key (*.json)|*.json", FileName = "ictc-key-cai-dat.json" })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        File.WriteAllText(dialog.FileName, new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                            .Serialize(core.Settings), new UTF8Encoding(false));
                    }
                    catch (Exception error) { Warn(this, error); }
                }
            };
            import.Click += (sender, args) =>
            {
                using (var dialog = new OpenFileDialog { Filter = "Cài đặt ICTC Key (*.json)|*.json" })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        if (new FileInfo(dialog.FileName).Length > 2 * 1024 * 1024) throw new InvalidDataException("Tệp vượt 2 MB.");
                        var incoming = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024, RecursionLimit = 8 }
                            .Deserialize<InputSettings>(File.ReadAllText(dialog.FileName));
                        if (incoming == null || incoming.Macros == null || incoming.AppModes == null || incoming.Excluded == null)
                            throw new InvalidDataException("Tệp không phải cài đặt ICTC Key.");
                        core.Replace(incoming, false);
                    }
                    catch (Exception error) { Warn(this, error); }
                }
            };
            reset.Click += (sender, args) =>
            {
                if (MessageBox.Show(this, "Đưa mọi tuỳ chọn về mặc định?", "ICTC Key", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                    core.Replace(new InputSettings(), true);
            };
        }
    }
}
