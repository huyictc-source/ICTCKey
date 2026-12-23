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
    // Trạng thái dùng chung: cài đặt, bộ gõ, và các sự kiện đồng bộ giữa các thẻ.
    internal sealed class Core : IDisposable
    {
        private static readonly Regex MacroKey = new Regex("^[A-Za-z][A-Za-z0-9]{0,31}$");
        public readonly InputSettings Settings = InputSettings.Load();
        public readonly InputHook Hook;
        public string LastError = "";
        public ReleaseInfo AvailableUpdate;

        public event EventHandler StateChanged;
        public event EventHandler SettingsReplaced;
        public event EventHandler MacrosChanged;
        public event EventHandler MessageChanged;
        public event EventHandler UpdateFound;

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
            Hook.Reload();
            Raise(MacrosChanged);
            Raise(SettingsReplaced);
        }

        public void AddMacro(string key, string body) { SetMacro(key, body, null); }

        public void RemoveMacro(string key)
        {
            Settings.Macros.Remove(key);
            Save();
            Hook.Reload();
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
            Hook.Reload();
            Raise(MacrosChanged);
            return added;
        }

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
            Hook.Reload();
            Theme.SetMode(Settings.ThemeMode);
            Raise(SettingsReplaced);
            Raise(MacrosChanged);
            Raise(StateChanged);
        }

        public async System.Threading.Tasks.Task<ReleaseInfo> CheckUpdateAsync(bool silent)
        {
            try
            {
                var info = await Updater.CheckAsync();
                Settings.LastUpdateCheck = DateTime.UtcNow.ToString("o");
                Save();
                if (info.IsNewer)
                {
                    AvailableUpdate = info;
                    Raise(UpdateFound);
                }
                return info;
            }
            catch (Exception)
            {
                if (silent) return null;
                throw;
            }
        }

        public void Dispose() { Hook.Dispose(); }
    }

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

        public bool Loading { get { return loading; } }

        public void Load()
        {
            loading = true;
            foreach (var loader in loaders) loader();
            loading = false;
        }

        public FlatCheckBox Check(string text, Func<bool> get, Action<bool> set, Action after = null)
        {
            var box = new FlatCheckBox(text);
            loaders.Add(() => box.Checked = get());
            box.CheckedChanged += (sender, args) =>
            {
                if (loading) return;
                set(box.Checked);
                core.Apply();
                if (after != null) after();
            };
            box.Checked = get();
            return box;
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

    // Dòng chia ngăn có tiêu đề nhỏ bên trái.
    internal sealed class SectionDivider : Control
    {
        public SectionDivider(string title)
        {
            Text = title;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw, true);
            Height = Theme.Px(24);
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            using (var font = Theme.Font(8.8f, FontStyle.Bold))
            {
                int textW = TextRenderer.MeasureText(Text, font, Size.Empty, TextFormatFlags.NoPrefix).Width + Theme.Px(6);
                TextRenderer.DrawText(g, Text, font, new Rectangle(0, 0, textW, Height), Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                int y = Height / 2;
                using (var pen = new Pen(Theme.Line, 1f))
                    g.DrawLine(pen, textW + Theme.Px(6), y, Width, y);
            }
        }
    }

    // Thẻ "Cơ bản" gọn 2 cột + phần Gõ tắt.
    internal sealed class BasicTab : Panel
    {
        public BasicTab(Core core)
        {
            Dock = DockStyle.Fill;
            Theme.Track(this, Role.Surface);
            var s = core.Settings;
            var bind = new Binder(core);

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 8,
                Padding = new Padding(Theme.Px(18), Theme.Px(14), Theme.Px(18), Theme.Px(10)),
                Margin = Padding.Empty
            };
            Theme.Track(grid, Role.Surface);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int r = 0; r < 5; r++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(31)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(28)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(36)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(31)));

            var left = new[]
            {
                bind.Check("Đặt dấu kiểu mới (hoà, thuý)", () => s.ModernTone, v => s.ModernTone = v),
                bind.Check("Đặt dấu tự do", () => s.FreeTone, v => s.FreeTone = v),
                bind.Check("Cho phép 'f j w z' làm phụ âm", () => s.FreeLetters, v => s.FreeLetters = v),
                bind.Check("Tự động viết hoa sau \"Enter . ! ?\"", () => s.AutoCaps, v => s.AutoCaps = v),
                bind.Check("Gõ nhanh (Quick Telex)", () => s.QuickTelex, v => s.QuickTelex = v)
            };
            var right = new[]
            {
                bind.Check("Bật kiểm tra chính tả", () => s.SpellCheck, v => s.SpellCheck = v),
                bind.Check("Tự sửa lỗi chính tả khi đang gõ", () => s.AutoCorrect, v => s.AutoCorrect = v),
                bind.Check("Tự động khôi phục phím với từ sai", () => s.SpellRestore, v => s.SpellRestore = v),
                bind.Check("Tắt TV khi Layout bàn phím khác US", () => s.OffNonUs, v => s.OffNonUs = v),
                bind.Check("Nhớ chế độ Việt/Anh theo ứng dụng", () => s.SmartSwitch, v => s.SmartSwitch = v)
            };

            for (int i = 0; i < 5; i++)
            {
                left[i].Dock = DockStyle.Fill;
                right[i].Dock = DockStyle.Fill;
                grid.Controls.Add(left[i], 0, i);
                grid.Controls.Add(right[i], 1, i);
            }

            var divider = new SectionDivider("Gõ tắt") { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(4), 0, 0) };
            grid.Controls.Add(divider, 0, 5);
            grid.SetColumnSpan(divider, 2);

            var macroOn = bind.Check("Cho phép gõ tắt", () => s.MacroEnabled, v => s.MacroEnabled = v);
            macroOn.Dock = DockStyle.Fill;
            var macroEn = bind.Check("Vẫn cho phép gõ tắt khi tắt gõ Tiếng Việt", () => s.MacroInEnglish, v => s.MacroInEnglish = v);
            macroEn.Dock = DockStyle.Fill;
            var macroClip = bind.Check("Sử dụng clipboard khi gõ tắt", () => s.MacroUseClipboard, v => s.MacroUseClipboard = v);
            macroClip.Dock = DockStyle.Fill;
            var btnRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(btnRow, Role.Surface);
            var macroBtn = new FlatButton("Bảng gõ tắt", false, "\uE70F")
            {
                Width = Theme.Px(134), Height = Theme.Px(32), Margin = new Padding(0, 2, Theme.Px(8), 2)
            };
            macroBtn.Click += (sender, args) =>
            {
                using (var dialog = new MacroDialog(core)) dialog.ShowDialog(FindForm());
            };
            var autoBtn = new FlatButton("Tùy chỉnh sửa lỗi", false, "\uE8C1")
            {
                Width = Theme.Px(156), Height = Theme.Px(32), Margin = new Padding(0, 2, 0, 2)
            };
            autoBtn.Click += (sender, args) =>
            {
                using (var dialog = new AutoCorrectDialog(core)) dialog.ShowDialog(FindForm());
            };
            btnRow.Controls.Add(macroBtn);
            btnRow.Controls.Add(autoBtn);

            grid.Controls.Add(macroOn, 0, 6);
            grid.Controls.Add(btnRow, 1, 6);
            grid.Controls.Add(macroEn, 0, 7);
            grid.Controls.Add(macroClip, 1, 7);

            Controls.Add(grid);
            bind.Load();
        }
    }

    // Thẻ "Phím tắt" gọn: Chuyển Việt/Anh + Chuyển mã clipboard.
    internal sealed class HotkeyTab : Panel
    {
        private readonly FlatCheckBox[] switchMods = new FlatCheckBox[4];
        private readonly FlatCheckBox[] convertMods = new FlatCheckBox[4];

        public HotkeyTab(Core core)
        {
            Dock = DockStyle.Fill;
            Theme.Track(this, Role.Surface);
            var s = core.Settings;
            var bind = new Binder(core);

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 8,
                Padding = new Padding(Theme.Px(18), Theme.Px(14), Theme.Px(18), Theme.Px(10)),
                Margin = Padding.Empty
            };
            Theme.Track(grid, Role.Surface);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(150)));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(26)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(36)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(38)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(34)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(32)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(34)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(36)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(38)));

            var div1 = new SectionDivider("Chuyển Việt / Anh") { Dock = DockStyle.Fill };
            grid.Controls.Add(div1, 0, 0);
            grid.SetColumnSpan(div1, 2);

            grid.Controls.Add(Lbl("Phím bổ trợ"), 0, 1);
            grid.Controls.Add(ModsRow(bind, core, switchMods, () => s.SwitchMods, v => s.SwitchMods = v), 1, 1);

            grid.Controls.Add(Lbl("Phím chính"), 0, 2);
            var swKey = bind.Combo(Keys2.Names, () => Keys2.IndexOf(s.SwitchKey), i => s.SwitchKey = Keys2.Codes[i]);
            swKey.Width = Theme.Px(210);
            swKey.Anchor = AnchorStyles.Left;
            grid.Controls.Add(swKey, 1, 2);

            var beep = bind.Check("Phát âm thanh khi chuyển Việt / Anh", () => s.Beep, v => s.Beep = v);
            beep.Dock = DockStyle.Fill;
            grid.Controls.Add(beep, 0, 3);
            grid.SetColumnSpan(beep, 2);

            var div2 = new SectionDivider("Chuyển mã clipboard") { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(4), 0, 0) };
            grid.Controls.Add(div2, 0, 4);
            grid.SetColumnSpan(div2, 2);

            var cvOn = bind.Check("Bật phím tắt chuyển mã nhanh clipboard", () => s.ConvertEnabled, v => s.ConvertEnabled = v);
            cvOn.Dock = DockStyle.Fill;
            grid.Controls.Add(cvOn, 0, 5);
            grid.SetColumnSpan(cvOn, 2);

            grid.Controls.Add(Lbl("Phím bổ trợ"), 0, 6);
            grid.Controls.Add(ModsRow(bind, core, convertMods, () => s.ConvertMods, v => s.ConvertMods = v), 1, 6);

            grid.Controls.Add(Lbl("Phím & kiểu"), 0, 7);
            var cvRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(cvRow, Role.Surface);
            var cvKey = bind.Combo(Keys2.Names, () => Keys2.IndexOf(s.ConvertKey), i => s.ConvertKey = Keys2.Codes[i]);
            cvKey.Width = Theme.Px(110);
            cvKey.Margin = new Padding(0, 2, Theme.Px(10), 0);
            var cvMode = bind.Combo(TextConverter.Modes, () => s.ConvertMode, i => s.ConvertMode = i);
            cvMode.Width = Theme.Px(230);
            cvMode.Margin = new Padding(0, 2, 0, 0);
            cvRow.Controls.Add(cvKey);
            cvRow.Controls.Add(cvMode);
            grid.Controls.Add(cvRow, 1, 7);

            Controls.Add(grid);
            bind.Load();
        }

        private static Label Lbl(string text)
        {
            var label = new Label { Text = text, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
            Theme.Track(label, Role.Muted);
            return label;
        }

        private static FlowLayoutPanel ModsRow(Binder bind, Core core, FlatCheckBox[] store, Func<int> get, Action<int> set)
        {
            string[] names = { "Ctrl", "Shift", "Alt", "Win" };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(flow, Role.Surface);
            for (int i = 0; i < 4; i++)
            {
                int bit = 1 << i;
                var box = new FlatCheckBox(names[i]) { FitText = true, Margin = new Padding(0, Theme.Px(3), Theme.Px(12), 0) };
                box.Size = box.GetPreferredSize(Size.Empty);
                store[i] = box;
                flow.Controls.Add(box);
                box.CheckedChanged += (sender, args) =>
                {
                    if (bind.Loading) return;
                    set(box.Checked ? get() | bit : get() & ~bit);
                    core.Apply();
                };
            }
            bind.OnLoad(() => { for (int i = 0; i < 4; i++) store[i].Checked = (get() & (1 << i)) != 0; });
            for (int i = 0; i < 4; i++) store[i].Checked = (get() & (1 << i)) != 0;
            return flow;
        }
    }

    // Thẻ "Hệ thống" gọn: Khởi động, Giao diện, Ứng dụng loại trừ, Sao lưu cài đặt.
    internal sealed class SystemTab : Panel
    {
        public SystemTab(Core core)
        {
            Dock = DockStyle.Fill;
            Theme.Track(this, Role.Surface);
            var s = core.Settings;
            var bind = new Binder(core);

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 7,
                Padding = new Padding(Theme.Px(18), Theme.Px(14), Theme.Px(18), Theme.Px(10)),
                Margin = Padding.Empty
            };
            Theme.Track(grid, Role.Surface);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(34)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(34)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(46)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(30)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(44)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(30)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(44)));

            var startup = bind.Check("Khởi động cùng Windows",
                () => { try { return InputSettings.RunAtStartup; } catch (Exception) { return false; } },
                v => { try { InputSettings.RunAtStartup = v; } catch (Exception error) { core.Say(error.Message); } });
            var minimized = bind.Check("Mở thu nhỏ ở khay hệ thống", () => s.StartMinimized, v => s.StartMinimized = v);
            var closeTray = bind.Check("Đóng cửa sổ thì thu xuống khay", () => s.CloseToTray, v => s.CloseToTray = v);
            var dblSpace = bind.Check("2 lần Space thành \". \" (chấm câu nhanh)", () => s.DoubleSpacePeriod, v => s.DoubleSpacePeriod = v);

            startup.Dock = minimized.Dock = closeTray.Dock = dblSpace.Dock = DockStyle.Fill;
            grid.Controls.Add(startup, 0, 0);
            grid.Controls.Add(minimized, 1, 0);
            grid.Controls.Add(closeTray, 0, 1);
            grid.Controls.Add(dblSpace, 1, 1);

            var themeLbl = new Label { Text = "Giao diện sáng / tối", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            Theme.Track(themeLbl, Role.Ink);
            var themePicker = new Segmented("Hệ thống", "Sáng", "Tối") { SelectedIndex = s.ThemeMode, Width = Theme.Px(260), Anchor = AnchorStyles.Left };
            themePicker.SelectedChanged += (sender, args) =>
            {
                if (bind.Loading) return;
                s.ThemeMode = themePicker.SelectedIndex;
                core.Save();
                Theme.SetMode(s.ThemeMode);
            };
            bind.OnLoad(() => themePicker.SelectedIndex = s.ThemeMode);
            grid.Controls.Add(themeLbl, 0, 2);
            grid.Controls.Add(themePicker, 1, 2);

            var divApps = new SectionDivider("Ứng dụng") { Dock = DockStyle.Fill };
            grid.Controls.Add(divApps, 0, 3);
            grid.SetColumnSpan(divApps, 2);

            var appsInfo = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            Theme.Track(appsInfo, Role.Muted);
            Action refreshAppsInfo = () =>
            {
                int ex = s.Excluded.Split(new[] { ',', ';', '\n', '\r', ' ' }, StringSplitOptions.RemoveEmptyEntries).Length;
                appsInfo.Text = ex + " ứng dụng loại trừ · " + s.AppModes.Count + " ứng dụng đã nhớ";
            };
            refreshAppsInfo();
            core.SettingsReplaced += (sender, args) => refreshAppsInfo();
            var appsBtn = new FlatButton("Quản lý ứng dụng", false, "\uE71D") { Anchor = AnchorStyles.Left, Width = Theme.Px(170) };
            appsBtn.Click += (sender, args) =>
            {
                using (var dialog = new AppsDialog(core)) dialog.ShowDialog(FindForm());
                refreshAppsInfo();
            };
            grid.Controls.Add(appsInfo, 0, 4);
            grid.Controls.Add(appsBtn, 1, 4);

            var divData = new SectionDivider("Dữ liệu & Sao lưu") { Dock = DockStyle.Fill };
            grid.Controls.Add(divData, 0, 5);
            grid.SetColumnSpan(divData, 2);

            var dataBar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(dataBar, Role.Surface);
            var updateBtn = new FlatButton("Cập nhật", true, "\uE896");
            var diagBtn = new FlatButton("Kiểm tra máy", false, "\uE9D9");
            var exportBtn = new FlatButton("Xuất", false, "\uEDE1");
            var importBtn = new FlatButton("Nhập", false, "\uE8B5");
            var folderBtn = new FlatButton("Thư mục", false, "\uE8B7");
            updateBtn.Click += async (sender, args) =>
            {
                updateBtn.Enabled = false;
                updateBtn.Text = "Đang kiểm tra…";
                try
                {
                    var info = await core.CheckUpdateAsync(false);
                    var form = FindForm() as MainWindow;
                    if (form != null) await form.HandleUpdateResultAsync(info);
                }
                catch (Exception error) { Warn(error); }
                finally
                {
                    if (!IsDisposed) { updateBtn.Text = "Cập nhật"; updateBtn.Enabled = true; }
                }
            };
            exportBtn.Click += (sender, args) => ExportSettings(core);
            importBtn.Click += (sender, args) => ImportSettings(core);
            folderBtn.Click += (sender, args) =>
            {
                try
                {
                    string dir = Path.GetDirectoryName(InputSettings.FilePath);
                    Directory.CreateDirectory(dir);
                    Process.Start(new ProcessStartInfo(dir) { UseShellExecute = true });
                }
                catch (Exception error) { Warn(error); }
            };
            diagBtn.Click += (sender, args) =>
            {
                using (var dialog = new DiagnosticsDialog(core)) dialog.ShowDialog(FindForm());
            };
            dataBar.Controls.AddRange(new Control[] { updateBtn, diagBtn, exportBtn, importBtn, folderBtn });
            grid.Controls.Add(dataBar, 0, 6);
            grid.SetColumnSpan(dataBar, 2);

            Controls.Add(grid);
            bind.Load();
        }

        private void ExportSettings(Core core)
        {
            using (var dialog = new SaveFileDialog { Filter = "Cài đặt ICTC Key (*.json)|*.json", FileName = "ictc-key-cai-dat.json" })
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dialog.FileName, new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                        .Serialize(core.Settings), new UTF8Encoding(false));
                }
                catch (Exception error) { Warn(error); }
            }
        }

        private void ImportSettings(Core core)
        {
            using (var dialog = new OpenFileDialog { Filter = "Cài đặt ICTC Key (*.json)|*.json" })
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    if (new FileInfo(dialog.FileName).Length > 2 * 1024 * 1024) throw new InvalidDataException("Tệp vượt 2 MB.");
                    var incoming = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024, RecursionLimit = 8 }
                        .Deserialize<InputSettings>(File.ReadAllText(dialog.FileName));
                    if (incoming == null || incoming.Macros == null || incoming.AppModes == null || incoming.Excluded == null)
                        throw new InvalidDataException("Tệp không phải cài đặt ICTC Key.");
                    core.Replace(incoming, false);
                }
                catch (Exception error) { Warn(error); }
            }
        }

        private void Warn(Exception error)
        {
            MessageBox.Show(FindForm(), error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Thẻ "Chuyển mã" gọn ngay trong cửa sổ chính.
    internal sealed class ConvertTab : Panel
    {
        private readonly Core core;
        private readonly TextBox source = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
            AccessibleName = "Văn bản cần chuyển" };
        private readonly TextBox result = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, ReadOnly = true,
            AccessibleName = "Kết quả chuyển" };
        private readonly Label status = new Label { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };

        public ConvertTab(Core core)
        {
            this.core = core;
            Dock = DockStyle.Fill;
            Theme.Track(this, Role.Surface);
            var s = core.Settings;
            var bind = new Binder(core);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                Padding = new Padding(Theme.Px(16), Theme.Px(12), Theme.Px(16), Theme.Px(10)),
                Margin = Padding.Empty
            };
            Theme.Track(layout, Role.Surface);
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(38)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(top, Role.Surface);
            var lbl = new Label { Text = "Kiểu chuyển:", AutoSize = true, Margin = new Padding(0, Theme.Px(6), Theme.Px(8), 0) };
            Theme.Track(lbl, Role.Muted);
            var mode = bind.Combo(TextConverter.Modes, () => s.ConvertMode, i => s.ConvertMode = i, Run);
            mode.Width = Theme.Px(260);
            top.Controls.Add(lbl);
            top.Controls.Add(mode);
            layout.Controls.Add(top, 0, 0);

            Theme.StyleInput(source);
            Theme.StyleInput(result);
            source.Dock = result.Dock = DockStyle.Fill;
            source.Font = result.Font = Theme.Font(10f);
            layout.Controls.Add(BoxWrap("Văn bản gốc", source), 0, 1);
            layout.Controls.Add(BoxWrap("Kết quả", result), 0, 2);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
            Theme.Track(bar, Role.Surface);
            var paste = new FlatButton("Dán", false, "\uE77F");
            var copy = new FlatButton("Sao chép kết quả", true, "\uE8C8");
            var clip = new FlatButton("Chuyển clipboard", false, "\uE8AB");
            Theme.Track(status, Role.Muted);
            status.Margin = new Padding(Theme.Px(8), Theme.Px(8), 0, 0);
            bar.Controls.AddRange(new Control[] { paste, copy, clip, status });
            layout.Controls.Add(bar, 0, 3);

            source.TextChanged += (sender, args) => Run();
            paste.Click += (sender, args) =>
            {
                try { source.Text = Clipboard.GetText(); status.Text = "Đã dán."; }
                catch (Exception error) { MessageBox.Show(FindForm(), error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            copy.Click += (sender, args) =>
            {
                if (result.Text.Length == 0) return;
                try { Clipboard.SetDataObject(result.Text, true, 5, 100); status.Text = "Đã sao chép."; }
                catch (Exception error) { MessageBox.Show(FindForm(), error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            clip.Click += (sender, args) => status.Text = ConvertClipboard(core) ? "Đã chuyển clipboard." : "Clipboard trống.";

            Controls.Add(layout);
            bind.Load();
        }

        private static Control BoxWrap(string caption, TextBox box)
        {
            var wrap = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 2, 0, 4) };
            Theme.Track(wrap, Role.Surface);
            wrap.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            wrap.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            wrap.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var lbl = new Label { Text = caption, AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
            Theme.Track(lbl, Role.Muted);
            var border = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = Padding.Empty };
            Theme.Track(border, Role.Line);
            border.Controls.Add(box);
            wrap.Controls.Add(lbl, 0, 0);
            wrap.Controls.Add(border, 0, 1);
            return wrap;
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

    // Hộp thoại Bảng gõ tắt (mở từ nút "Bảng gõ tắt" trong thẻ Cơ bản).
    internal sealed class MacroDialog : Form
    {
        private readonly Core core;
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false,
            HideSelection = false, ShowItemToolTips = true, AccessibleName = "Danh sách gõ tắt" };
        private readonly FlatButton edit = new FlatButton("Sửa", false);
        private readonly FlatButton remove = new FlatButton("Xóa", false);
        private readonly FlatButton export = new FlatButton("Xuất JSON", false);
        private readonly Label count = new Label { AutoSize = true };

        public MacroDialog(Core core)
        {
            this.core = core;
            Text = "Bảng gõ tắt";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9.5f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(580, 420);
            MinimumSize = new Size(480, 340);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(14) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var card = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            Theme.Track(card, Role.Line);
            Theme.StyleList(list);
            list.Columns.Add("Mã gõ tắt", 150);
            list.Columns.Add("Nội dung", 360);
            list.ClientSizeChanged += (sender, args) =>
            {
                if (list.Columns.Count == 2) list.Columns[1].Width = Math.Max(120, list.ClientSize.Width - list.Columns[0].Width);
            };
            card.Controls.Add(list);
            root.Controls.Add(card, 0, 0);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
            var add = new FlatButton("Thêm", true, "\uE710");
            var import = new FlatButton("Nhập JSON", false);
            var close = new FlatButton("Đóng", false) { DialogResult = DialogResult.OK };
            Theme.Track(count, Role.Muted);
            count.Margin = new Padding(8, 8, 0, 0);
            bar.Controls.AddRange(new Control[] { add, edit, remove, import, export, close, count });
            root.Controls.Add(bar, 0, 1);
            Controls.Add(root);
            CancelButton = close;

            add.Click += (sender, args) => Run(() => Edit(null));
            edit.Click += (sender, args) => Run(() => Edit(Selected()));
            remove.Click += (sender, args) => Run(Delete);
            import.Click += (sender, args) => Run(Import);
            export.Click += (sender, args) => Run(Export);
            list.SelectedIndexChanged += (sender, args) => Buttons();
            list.DoubleClick += (sender, args) => Run(() => Edit(Selected()));
            Fill();
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error) { MessageBox.Show(this, error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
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
            count.Text = core.Settings.Macros.Count + " mục";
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
                        Fill();
                        break;
                    }
                    catch (Exception error) { MessageBox.Show(this, error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
                }
            }
        }

        private void Delete()
        {
            string key = Selected();
            if (key == null || MessageBox.Show(this, "Xóa gõ tắt “" + key + "”?", "ICTC Key", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            core.RemoveMacro(key);
            Fill();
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
                Fill();
                count.Text = "+" + added + ", bỏ qua " + skipped;
            }
        }

        private void Export()
        {
            using (var dialog = new SaveFileDialog { Filter = "Gõ tắt JSON (*.json)|*.json", FileName = "ictc-key-go-tat.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                File.WriteAllText(dialog.FileName, new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                    .Serialize(core.Settings.Macros), new UTF8Encoding(false));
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
            Font = Theme.Font(9.5f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 145);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var label = new Label { Text = "Chọn ứng dụng đang chạy hoặc nhập tên tệp (ví dụ notepad)", AutoSize = false,
                Dock = DockStyle.Top, Height = 32, ForeColor = Theme.Ink };
            names.AccessibleName = "Tên ứng dụng";
            foreach (string name in Process.GetProcesses().Where(p => SafeTitle(p).Length > 0)
                .Select(p => p.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                names.Items.Add(name);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8) };
            var ok = new FlatButton("Thêm", true) { DialogResult = DialogResult.OK };
            var cancel = new FlatButton("Hủy", false) { DialogResult = DialogResult.Cancel };
            buttons.Controls.AddRange(new Control[] { ok, cancel });
            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 0) };
            body.Controls.Add(names);
            body.Controls.Add(label);
            Controls.Add(body);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private static string SafeTitle(Process process)
        {
            try { return process.MainWindowTitle ?? ""; }
            catch (Exception) { return ""; }
        }
    }

    // Hộp thoại quản lý Ứng dụng tắt bộ gõ và Chế độ đã nhớ.
    internal sealed class AppsDialog : Form
    {
        private readonly Core core;
        private readonly ListView excluded = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false, HideSelection = false };
        private readonly ListView remembered = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false, HideSelection = false };
        private readonly FlatButton remove = new FlatButton("Xóa", false);
        private readonly FlatButton forget = new FlatButton("Xóa mục chọn", false);

        public AppsDialog(Core core)
        {
            this.core = core;
            Text = "Quản lý ứng dụng";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9.5f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(540, 450);
            MinimumSize = new Size(440, 380);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(14) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            root.Controls.Add(new Label { Text = "Ứng dụng tắt bộ gõ", AutoSize = true, Font = Theme.Font(9.5f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) }, 0, 0);
            Theme.StyleList(excluded);
            excluded.Columns.Add("Tên tệp chương trình", 300);
            excluded.ClientSizeChanged += (sender, args) => { if (excluded.Columns.Count == 1) excluded.Columns[0].Width = Math.Max(120, excluded.ClientSize.Width); };
            var c1 = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            Theme.Track(c1, Role.Line);
            c1.Controls.Add(excluded);
            root.Controls.Add(c1, 0, 1);

            var add = new FlatButton("Thêm ứng dụng", true, "\uE710");
            var b1 = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 6, 0, 10) };
            b1.Controls.AddRange(new Control[] { add, remove });
            root.Controls.Add(b1, 0, 2);

            root.Controls.Add(new Label { Text = "Chế độ Việt/Anh đã nhớ", AutoSize = true, Font = Theme.Font(9.5f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) }, 0, 3);
            Theme.StyleList(remembered);
            remembered.Columns.Add("Ứng dụng", 260);
            remembered.Columns.Add("Chế độ", 150);
            remembered.ClientSizeChanged += (sender, args) =>
            {
                if (remembered.Columns.Count == 2) remembered.Columns[1].Width = Math.Max(100, remembered.ClientSize.Width - remembered.Columns[0].Width);
            };
            var c2 = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            Theme.Track(c2, Role.Line);
            c2.Controls.Add(remembered);
            root.Controls.Add(c2, 0, 4);

            var clear = new FlatButton("Xóa tất cả", false);
            var close = new FlatButton("Đóng", false) { DialogResult = DialogResult.OK };
            var b2 = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
            b2.Controls.AddRange(new Control[] { forget, clear, close });
            root.Controls.Add(b2, 0, 5);
            Controls.Add(root);
            CancelButton = close;

            add.Click += (sender, args) => AddApp();
            remove.Click += (sender, args) => RemoveApp();
            excluded.SelectedIndexChanged += (sender, args) => Buttons();
            remembered.SelectedIndexChanged += (sender, args) => Buttons();
            forget.Click += (sender, args) =>
            {
                if (remembered.SelectedItems.Count == 0) return;
                core.Settings.AppModes.Remove((string)remembered.SelectedItems[0].Tag);
                core.Apply();
                FillRemembered();
            };
            clear.Click += (sender, args) => { core.Settings.AppModes.Clear(); core.Apply(); FillRemembered(); };
            FillExcluded();
            FillRemembered();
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

    // Hộp thoại Gõ thử nhanh.
    internal sealed class TestDialog : Form
    {
        public TestDialog()
        {
            Text = "Gõ thử tiếng Việt";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(10f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ClientSize = new Size(480, 220);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var box = new TextBox { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, Font = Theme.Font(11f) };
            Theme.StyleInput(box);
            var wrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14) };
            var border = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            Theme.Track(border, Role.Line);
            border.Controls.Add(box);
            wrap.Controls.Add(border);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 6, 12, 6) };
            var close = new FlatButton("Đóng", true) { DialogResult = DialogResult.OK };
            var clear = new FlatButton("Xóa", false);
            clear.Click += (sender, args) => { box.Clear(); box.Focus(); };
            footer.Controls.AddRange(new Control[] { close, clear });
            Controls.Add(wrap);
            Controls.Add(footer);
            CancelButton = close;
            ActiveControl = box;
        }
    }

    // Hộp thoại cấu hình chuyên sâu Tự sửa lỗi chính tả khi đang gõ.
    internal sealed class AutoCorrectDialog : Form
    {
        private readonly Core core;
        private readonly ListView list = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false, HideSelection = false };
        private readonly FlatButton removeBtn = new FlatButton("Xóa quy tắc", false);
        private readonly TextBox ignoredBox = new TextBox { Dock = DockStyle.Fill };

        public AutoCorrectDialog(Core core)
        {
            this.core = core;
            Text = "Tự sửa lỗi chính tả khi đang gõ";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9.5f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(560, 490);
            MinimumSize = new Size(480, 420);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var s = core.Settings;
            var bind = new Binder(core);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(14) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Thống kê phiên hiện tại.
            string statText = "Từ điển tích hợp: " + (LiveCorrector.SingleWordRules.Count + LiveCorrector.TwoWordRules.Count) +
                " quy tắc · Đã tự sửa trong phiên: " + core.Hook.FixedCount +
                (String.IsNullOrEmpty(core.Hook.LastFix) ? "" : " (gần nhất: " + core.Hook.LastFix + ")");
            var statLbl = new Label { Text = statText, AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
            Theme.Track(statLbl, Role.Muted);
            root.Controls.Add(statLbl, 0, 0);

            var opts = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 3, Margin = new Padding(0, 0, 0, 8) };
            opts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            opts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            opts.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(30)));
            opts.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(30)));
            opts.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(30)));
            var c1 = bind.Check("Sửa đơn từ & cụm 2 từ sai chính tả", () => s.AutoCorrectSpelling, v => s.AutoCorrectSpelling = v);
            var c2 = bind.Check("Sửa lặp từ ngẫu nhiên (trừ từ láy)", () => s.AutoCorrectRepeat, v => s.AutoCorrectRepeat = v);
            var c3 = bind.Check("Bỏ khoảng trắng thừa trước dấu câu", () => s.AutoCorrectPunct, v => s.AutoCorrectPunct = v);
            var c4 = bind.Check("Hoàn tác Backspace & tự học bỏ qua", () => s.AutoCorrectUndo, v => s.AutoCorrectUndo = v);
            var c5 = bind.Check("Gõ tắt chat (ko → không, đc → được)", () => s.ChatShorthand, v => s.ChatShorthand = v);
            var c6 = bind.Check("2 lần Space thành \". \"", () => s.DoubleSpacePeriod, v => s.DoubleSpacePeriod = v);
            c1.Dock = c2.Dock = c3.Dock = c4.Dock = c5.Dock = c6.Dock = DockStyle.Fill;
            opts.Controls.Add(c1, 0, 0);
            opts.Controls.Add(c2, 1, 0);
            opts.Controls.Add(c3, 0, 1);
            opts.Controls.Add(c4, 1, 1);
            opts.Controls.Add(c5, 0, 2);
            opts.Controls.Add(c6, 1, 2);
            root.Controls.Add(opts, 0, 1);

            var lblCustom = new Label { Text = "Quy tắc tự sửa cá nhân (gõ sai → tự đổi thành)", AutoSize = true, Font = Theme.Font(9.5f, FontStyle.Bold), Margin = new Padding(0, 4, 0, 4) };
            Theme.Track(lblCustom, Role.Ink);
            root.Controls.Add(lblCustom, 0, 3);

            Theme.StyleList(list);
            list.Columns.Add("Từ / cụm gõ sai", 210);
            list.Columns.Add("Tự sửa thành", 290);
            list.ClientSizeChanged += (sender, args) =>
            {
                if (list.Columns.Count == 2) list.Columns[1].Width = Math.Max(120, list.ClientSize.Width - list.Columns[0].Width);
            };
            var listWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1) };
            Theme.Track(listWrap, Role.Line);
            listWrap.Controls.Add(list);
            root.Controls.Add(listWrap, 0, 4);

            var addBtn = new FlatButton("Thêm quy tắc", true, "\uE710");
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 6, 0, 8) };
            bar.Controls.AddRange(new Control[] { addBtn, removeBtn });
            root.Controls.Add(bar, 0, 5);

            var ignLbl = new Label { Text = "Từ / cụm từ loại trừ (không tự sửa, cách nhau bằng dấu phẩy):", AutoSize = true, Margin = new Padding(0, 2, 0, 3) };
            Theme.Track(ignLbl, Role.Muted);
            root.Controls.Add(ignLbl, 0, 6);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Theme.StyleInput(ignoredBox);
            ignoredBox.Text = s.IgnoredWords ?? "";
            var ignWrap = new Panel { Dock = DockStyle.Fill, Height = Theme.Px(30), Padding = new Padding(6, 5, 6, 4), Margin = new Padding(0, 2, 10, 2) };
            Theme.Track(ignWrap, Role.Input);
            ignWrap.Controls.Add(ignoredBox);
            var closeBtn = new FlatButton("Đóng", true) { DialogResult = DialogResult.OK, Margin = Padding.Empty };
            bottom.Controls.Add(ignWrap, 0, 0);
            bottom.Controls.Add(closeBtn, 1, 0);
            root.Controls.Add(bottom, 0, 7);

            Controls.Add(root);
            CancelButton = closeBtn;

            addBtn.Click += (sender, args) => AddCustom();
            removeBtn.Click += (sender, args) => RemoveCustom();
            list.SelectedIndexChanged += (sender, args) => removeBtn.Enabled = list.SelectedItems.Count > 0;
            FormClosing += (sender, args) =>
            {
                s.IgnoredWords = ignoredBox.Text.Trim();
                core.Save();
            };

            Fill();
            bind.Load();
        }

        private void Fill()
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var pair in core.Settings.CustomCorrections.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                list.Items.Add(new ListViewItem(new[] { pair.Key, pair.Value }) { Tag = pair.Key });
            list.EndUpdate();
            removeBtn.Enabled = list.SelectedItems.Count > 0;
        }

        private void AddCustom()
        {
            using (var dialog = new FieldsDialog("Thêm quy tắc tự sửa", "Lưu",
                new[] { "Từ hoặc cụm 2 từ gõ sai (ví dụ: bổ xung)", "Tự sửa thành (ví dụ: bổ sung)" }, new[] { "", "" }, -1))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string wrong = dialog.Value(0).Trim();
                string right = dialog.Value(1).Trim();
                if (wrong.Length == 0 || right.Length == 0) return;
                core.Settings.CustomCorrections[wrong] = right;
                core.Save();
                Fill();
            }
        }

        private void RemoveCustom()
        {
            if (list.SelectedItems.Count == 0) return;
            core.Settings.CustomCorrections.Remove((string)list.SelectedItems[0].Tag);
            core.Save();
            Fill();
        }
    }

    // Hộp thoại Kiểm tra máy: phát hiện xung đột bộ gõ, bàn phím Windows và bật nhật ký riêng tư.
    internal sealed class DiagnosticsDialog : Form
    {
        public DiagnosticsDialog(Core core)
        {
            Text = "Kiểm tra máy & Chẩn đoán";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9.5f);
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            ClientSize = new Size(580, 420);
            MinimumSize = new Size(480, 340);
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);

            var s = core.Settings;
            var bind = new Binder(core);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(14) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Theme.Px(34)));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var report = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9.5f), Text = Diagnostics.BuildReport(core)
            };
            Theme.StyleInput(report);
            var boxWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), Margin = new Padding(0, 0, 0, 8) };
            Theme.Track(boxWrap, Role.Line);
            boxWrap.Controls.Add(report);
            root.Controls.Add(boxWrap, 0, 0);

            var logToggle = bind.Check("Ghi nhật ký chẩn đoán (chỉ lưu sự kiện, tuyệt đối không lưu chữ gõ)",
                () => s.DiagnosticLog, v => s.DiagnosticLog = v);
            logToggle.Dock = DockStyle.Fill;
            root.Controls.Add(logToggle, 0, 1);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            var refreshBtn = new FlatButton("Quét lại", false, "\uE72C");
            var copyBtn = new FlatButton("Sao chép báo cáo", true, "\uE8C8");
            var openLogBtn = new FlatButton("Mở tệp nhật ký", false, "\uE8A5");
            var closeBtn = new FlatButton("Đóng", false) { DialogResult = DialogResult.OK };
            refreshBtn.Click += (sender, args) => report.Text = Diagnostics.BuildReport(core);
            copyBtn.Click += (sender, args) =>
            {
                try { Clipboard.SetDataObject(report.Text, true, 3, 50); copyBtn.Text = "✓ Đã sao chép"; }
                catch (Exception) { }
            };
            openLogBtn.Click += (sender, args) =>
            {
                try
                {
                    if (!File.Exists(Diagnostics.LogPath))
                        MessageBox.Show(this, "Chưa có tệp nhật ký. Hãy bật tùy chọn ghi nhật ký trước.", "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else Process.Start(new ProcessStartInfo(Diagnostics.LogPath) { UseShellExecute = true });
                }
                catch (Exception error) { MessageBox.Show(this, error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            bar.Controls.AddRange(new Control[] { refreshBtn, copyBtn, openLogBtn, closeBtn });
            root.Controls.Add(bar, 0, 2);
            Controls.Add(root);
            CancelButton = closeBtn;
            bind.Load();
        }
    }
}
