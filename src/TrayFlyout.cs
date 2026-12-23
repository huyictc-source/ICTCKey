using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;

namespace ICTCKey
{
    // Bảng điều khiển nhanh kiểu Windows 11 khi bấm chuột phải vào biểu tượng khay hệ thống.
    internal sealed class TrayFlyout : Form
    {
        private readonly Core core;
        private readonly Action<int, int> openPage;
        private readonly Action openMacros;
        private readonly Action openTest;
        private readonly Action restartApp;
        private readonly Action runAsAdmin;
        private readonly Action quitApp;
        private readonly Action runUpdate;
        private readonly bool isAdmin;

        private PillGroup modePills;
        private PillGroup powerPills;
        private PillGroup methodPills;
        private PillGroup encodingPills;
        private Label methodInfo;
        private Label encodingInfo;
        private QuickTile spellTile, macroTile, smartTile;
        private FlyoutRow macroRow, clipRow, updateRow;
        private FooterAction adminBtn;
        private IconAction themeBtn;
        private bool syncing;
        private bool suppressDeactivate;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                cp.ExStyle |= 0x00000080;    // WS_EX_TOOLWINDOW (không hiện trên Alt+Tab / taskbar)
                return cp;
            }
        }

        public TrayFlyout(Core core, Action<int, int> openPage, Action openMacros, Action openTest,
            Action restartApp, Action runAsAdmin, Action quitApp, Action runUpdate = null)
        {
            this.core = core;
            this.openPage = openPage;
            this.openMacros = openMacros;
            this.openTest = openTest;
            this.restartApp = restartApp;
            this.runAsAdmin = runAsAdmin;
            this.quitApp = quitApp;
            this.runUpdate = runUpdate;

            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    isAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception) { }

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9.5f);
            KeyPreview = true;

            ClientSize = new Size(Theme.Px(332), Theme.Px(528));
            Theme.Track(this, Role.Surface);

            BuildLayout();

            HandleCreated += (sender, args) => ApplyWin11Frame();
            Theme.Changed += (sender, args) =>
            {
                ApplyWin11Frame();
                UpdateThemeButton();
                Invalidate(true);
            };
            core.StateChanged += (sender, args) => Sync();
            core.SettingsReplaced += (sender, args) => Sync();
            core.MacrosChanged += (sender, args) => Sync();
            core.UpdateFound += (sender, args) => Sync();

            KeyDown += (sender, args) => { if (args.KeyCode == Keys.Escape) Hide(); };
            Deactivate += (sender, args) => { if (!suppressDeactivate && Visible) Hide(); };

            Sync();
        }

        private void ApplyWin11Frame()
        {
            try
            {
                if (!IsHandleCreated) return;
                int round = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(Handle, 33, ref round, 4);
                int dark = Theme.Dark ? 1 : 0;
                DwmSetWindowAttribute(Handle, 20, ref dark, 4);
            }
            catch (Exception) { }
        }

        public void ShowAtCursor()
        {
            Sync();
            Point cursor = Cursor.Position;
            Rectangle work = Screen.FromPoint(cursor).WorkingArea;
            int x = cursor.X - Width / 2;
            int y = cursor.Y - Height - Theme.Px(12);
            if (y < work.Top + 8) y = cursor.Y + Theme.Px(12);
            if (x + Width > work.Right - 8) x = work.Right - Width - 8;
            if (x < work.Left + 8) x = work.Left + 8;
            if (y + Height > work.Bottom - 8) y = work.Bottom - Height - 8;
            Location = new Point(x, y);
            suppressDeactivate = true;
            Show();
            Activate();
            BeginInvoke(new Action(() => suppressDeactivate = false));
        }

        public void SuppressAutoHide() { suppressDeactivate = true; }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Line, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        private void BuildLayout()
        {
            int pad = Theme.Px(14);
            int w = ClientSize.Width - pad * 2;
            int y = Theme.Px(12);

            // 1. Tiêu đề: Logo + ICTC Key | Phiên bản + nút đổi chủ đề.
            var logo = new PictureBox
            {
                Size = new Size(Theme.Px(22), Theme.Px(22)),
                Location = new Point(pad, y + Theme.Px(2)),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ICTCKey.Icon"))
                    if (stream != null) logo.Image = new Icon(stream).ToBitmap();
            }
            catch (Exception) { }
            Controls.Add(logo);

            var brand = new Label
            {
                Text = "ICTC Key",
                AutoSize = true,
                Font = Theme.Font(10.5f, FontStyle.Bold),
                Location = new Point(pad + Theme.Px(28), y + Theme.Px(2)),
                BackColor = Color.Transparent
            };
            Theme.Track(brand, Role.Ink);
            Controls.Add(brand);

            Version ver = Assembly.GetExecutingAssembly().GetName().Version;
            var verLbl = new Label
            {
                Text = ver.Major + "." + ver.Minor + "." + ver.Build + (isAdmin ? " · Admin" : ""),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Font = Theme.Font(8.5f),
                Size = new Size(Theme.Px(120), Theme.Px(24)),
                Location = new Point(ClientSize.Width - pad - Theme.Px(150), y + Theme.Px(1)),
                BackColor = Color.Transparent
            };
            Theme.Track(verLbl, Role.Muted);
            Controls.Add(verLbl);

            themeBtn = new IconAction(Theme.Dark ? "\uE706" : "\uE708")
            {
                Size = new Size(Theme.Px(26), Theme.Px(26)),
                Location = new Point(ClientSize.Width - pad - Theme.Px(26), y)
            };
            themeBtn.Click += (sender, args) =>
            {
                core.Settings.ThemeMode = Theme.Dark ? 1 : 2;
                core.Save();
                Theme.SetMode(core.Settings.ThemeMode);
            };
            Controls.Add(themeBtn);
            y += Theme.Px(34);

            // 2. Hàng V/E và Bật/Tắt bộ gõ.
            modePills = new PillGroup(true, "V", "E")
            {
                Location = new Point(pad, y),
                Size = new Size(Theme.Px(104), Theme.Px(32)),
                Font = Theme.Font(10f, FontStyle.Bold)
            };
            modePills.SelectedChanged += (sender, args) =>
            {
                if (syncing) return;
                if (!core.Running) core.SetPower(true);
                core.Hook.SetVietnamese(modePills.SelectedIndex == 0);
            };
            Controls.Add(modePills);

            powerPills = new PillGroup(true, "Bật", "Tắt")
            {
                Location = new Point(ClientSize.Width - pad - Theme.Px(122), y),
                Size = new Size(Theme.Px(122), Theme.Px(32)),
                Font = Theme.Font(9.5f, FontStyle.Bold)
            };
            powerPills.SelectedChanged += (sender, args) =>
            {
                if (!syncing) core.SetPower(powerPills.SelectedIndex == 0);
            };
            Controls.Add(powerPills);
            y += Theme.Px(42);

            // Đường phân cách mảnh.
            AddLine(pad, y, w);
            y += Theme.Px(10);

            // 3. KIỂU GÕ.
            AddSectionHeader("KIỂU GÕ", pad, y, w, out methodInfo);
            y += Theme.Px(20);
            methodPills = new PillGroup(false, "Telex", "VNI", "Đơn giản", "VIQR")
            {
                Location = new Point(pad, y),
                Size = new Size(w, Theme.Px(30)),
                Font = Theme.Font(9f)
            };
            methodPills.SelectedChanged += (sender, args) =>
            {
                if (syncing) return;
                core.Settings.Method = methodPills.SelectedIndex;
                core.Apply();
            };
            Controls.Add(methodPills);
            y += Theme.Px(38);

            // 4. BẢNG MÃ.
            AddSectionHeader("BẢNG MÃ", pad, y, w, out encodingInfo);
            y += Theme.Px(20);
            encodingPills = new PillGroup(false, "Unicode dựng sẵn", "Unicode tổ hợp")
            {
                Location = new Point(pad, y),
                Size = new Size(w, Theme.Px(30)),
                Font = Theme.Font(9f)
            };
            encodingPills.SelectedChanged += (sender, args) =>
            {
                if (syncing) return;
                core.Settings.Decomposed = encodingPills.SelectedIndex == 1;
                core.Apply();
            };
            Controls.Add(encodingPills);
            y += Theme.Px(40);

            // 5. Ba ô bật/tắt nhanh kiểu Windows 11 Quick Settings.
            int tileGap = Theme.Px(8);
            int tileW = (w - tileGap * 2) / 3;
            int tileH = Theme.Px(58);
            spellTile = new QuickTile("\uE73E", "Chính tả") { Location = new Point(pad, y), Size = new Size(tileW, tileH) };
            macroTile = new QuickTile("\uE70F", "Gõ tắt") { Location = new Point(pad + tileW + tileGap, y), Size = new Size(tileW, tileH) };
            smartTile = new QuickTile("\uE71D", "Theo ứng dụng") { Location = new Point(pad + (tileW + tileGap) * 2, y), Size = new Size(w - (tileW + tileGap) * 2, tileH) };
            spellTile.Click += (sender, args) =>
            {
                bool next = !(core.Settings.SpellCheck && core.Settings.AutoCorrect);
                core.Settings.SpellCheck = next;
                core.Settings.AutoCorrect = next;
                core.Apply();
            };
            macroTile.Click += (sender, args) => { core.Settings.MacroEnabled = !core.Settings.MacroEnabled; core.Apply(); };
            smartTile.Click += (sender, args) => { core.Settings.SmartSwitch = !core.Settings.SmartSwitch; core.Apply(); };
            Controls.AddRange(new Control[] { spellTile, macroTile, smartTile });
            y += tileH + Theme.Px(10);

            // 6. Danh sách tác vụ nhanh.
            int rowH = Theme.Px(31);
            updateRow = AddActionRow("\uE896", "Kiểm tra cập nhật...", "", pad, y, w, rowH, () =>
            {
                Hide();
                if (core.AvailableUpdate != null && core.AvailableUpdate.IsNewer && runUpdate != null) runUpdate();
                else openPage(3, 0);
            });
            y += rowH;
            AddActionRow("\uE734", "Trợ lý AI (Sửa, Tóm tắt, Dịch)...", "", pad, y, w, rowH, () => { Hide(); openPage(1, 0); });
            y += rowH;
            clipRow = AddActionRow("\uE77F", "Chuyển mã Clipboard", "Ctrl+Shift+F6", pad, y, w, rowH, () =>
            {
                bool ok = ConvertTab.ConvertClipboard(core);
                clipRow.Hint = ok ? "✓ Đã chuyển" : "Trống";
            });
            y += rowH;
            AddActionRow("\uE8AB", "Chuyển mã văn bản...", "", pad, y, w, rowH, () => { Hide(); openPage(4, 0); });
            y += rowH;
            macroRow = AddActionRow("\uE70F", "Bảng gõ tắt...", "", pad, y, w, rowH, () => { Hide(); openMacros(); });
            y += rowH;
            AddActionRow("\uE8A5", "Mẫu văn bản ICTC...", "Ctrl+F", pad, y, w, rowH, () => { Hide(); openPage(5, 0); });
            y += rowH;
            AddActionRow("\uE721", "Rà soát văn bản...", "", pad, y, w, rowH, () => { Hide(); openPage(5, 1); });
            y += rowH;
            AddActionRow("\uE765", "Gõ thử nhanh...", "", pad, y, w, rowH, () => { Hide(); openTest(); });
            y += rowH + Theme.Px(8);

            // 7. Thanh chân 4 nút biểu tượng (Cài đặt | Khởi động lại | Chạy Admin | Thoát).
            AddLine(0, y, ClientSize.Width);
            y += Theme.Px(6);
            int footH = Theme.Px(48);
            int colW = ClientSize.Width / 4;
            var settingsBtn = new FooterAction("\uE713", "Cài đặt") { Bounds = new Rectangle(0, y, colW, footH) };
            var restartBtn = new FooterAction("\uE72C", "Khởi động lại") { Bounds = new Rectangle(colW, y, colW, footH) };
            adminBtn = new FooterAction("\uEA18", isAdmin ? "Đang Admin" : "Chạy Admin") { Bounds = new Rectangle(colW * 2, y, colW, footH), Enabled = !isAdmin };
            var exitBtn = new FooterAction("\uE7E8", "Thoát") { Bounds = new Rectangle(colW * 3, y, ClientSize.Width - colW * 3, footH) };

            settingsBtn.Click += (sender, args) => { Hide(); openPage(0, 0); };
            restartBtn.Click += (sender, args) => { Hide(); restartApp(); };
            adminBtn.Click += (sender, args) => { Hide(); runAsAdmin(); };
            exitBtn.Click += (sender, args) => { Hide(); quitApp(); };
            Controls.AddRange(new Control[] { settingsBtn, restartBtn, adminBtn, exitBtn });
            ClientSize = new Size(ClientSize.Width, y + footH + Theme.Px(6));
        }

        private void AddLine(int x, int y, int width)
        {
            var line = new Panel { Location = new Point(x, y), Size = new Size(width, 1) };
            Theme.Track(line, Role.Line);
            Controls.Add(line);
        }

        private void AddSectionHeader(string title, int x, int y, int width, out Label right)
        {
            var left = new Label
            {
                Text = title, AutoSize = true, Font = Theme.Font(8f, FontStyle.Bold),
                Location = new Point(x, y), BackColor = Color.Transparent
            };
            Theme.Track(left, Role.Muted);
            Controls.Add(left);
            right = new Label
            {
                AutoSize = false, Font = Theme.Font(8.5f), TextAlign = ContentAlignment.TopRight,
                Location = new Point(x + width / 2, y), Size = new Size(width / 2, Theme.Px(18)),
                BackColor = Color.Transparent
            };
            Theme.Track(right, Role.Muted);
            Controls.Add(right);
        }

        private FlyoutRow AddActionRow(string glyph, string text, string hint, int x, int y, int w, int h, Action onClick)
        {
            var row = new FlyoutRow(glyph, text, hint) { Location = new Point(x, y), Size = new Size(w, h) };
            row.Click += (sender, args) => onClick();
            Controls.Add(row);
            return row;
        }

        private void UpdateThemeButton()
        {
            if (themeBtn != null) themeBtn.Glyph = Theme.Dark ? "\uE706" : "\uE708";
        }

        private void Sync()
        {
            if (modePills == null) return;
            syncing = true;
            var s = core.Settings;
            modePills.SelectedIndex = core.Hook.Vietnamese ? 0 : 1;
            modePills.Enabled = core.Running;
            powerPills.SelectedIndex = core.Running ? 0 : 1;
            methodPills.SelectedIndex = Math.Max(0, Math.Min(3, s.Method));
            encodingPills.SelectedIndex = s.Decomposed ? 1 : 0;

            string[] mNames = { "Gõ kiểu Telex", "Gõ kiểu VNI", "Telex đơn giản", "Gõ kiểu VIQR" };
            methodInfo.Text = mNames[methodPills.SelectedIndex];
            encodingInfo.Text = s.Decomposed ? "Tổ hợp (NFD)" : "Unicode (NFC)";

            spellTile.Checked = s.SpellCheck || s.AutoCorrect;
            macroTile.Checked = s.MacroEnabled;
            smartTile.Checked = s.SmartSwitch;
            macroRow.Hint = s.Macros.Count + " mục";
            clipRow.Hint = FormatHotkey(s.ConvertMods, s.ConvertKey);
            if (updateRow != null)
            {
                bool hasNew = core.AvailableUpdate != null && core.AvailableUpdate.IsNewer;
                updateRow.Text = hasNew ? "Đã có bản mới " + core.AvailableUpdate.Tag + " — Cập nhật!" : "Kiểm tra cập nhật...";
                updateRow.Hint = hasNew ? "Mới" : "";
                updateRow.AccentHighlight = hasNew;
            }
            UpdateThemeButton();
            syncing = false;
        }

        private static string FormatHotkey(int mods, int key)
        {
            string result = "";
            if ((mods & 1) != 0) result += "Ctrl+";
            if ((mods & 2) != 0) result += "Shift+";
            if ((mods & 4) != 0) result += "Alt+";
            if ((mods & 8) != 0) result += "Win+";
            int idx = Keys2.IndexOf(key);
            if (idx > 0) result += Keys2.Names[idx];
            else if (result.EndsWith("+", StringComparison.Ordinal)) result = result.Substring(0, result.Length - 1);
            return result;
        }

        // Nhóm nút viên thuốc (pill) gọn gàng, hỗ trợ nền hộp chung hoặc các viên rời.
        private sealed class PillGroup : Control
        {
            private readonly bool boxed;
            private readonly string[] labels;
            private int selected;
            private int hovered = -1;
            public event EventHandler SelectedChanged;

            public PillGroup(bool boxed, params string[] labels)
            {
                this.boxed = boxed;
                this.labels = labels;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw, true);
                Cursor = Cursors.Hand;
                EventHandler repaint = (sender, e) => Invalidate();
                Theme.Changed += repaint;
                Disposed += (sender, e) => Theme.Changed -= repaint;
            }

            public int SelectedIndex
            {
                get { return selected; }
                set { if (selected != value) { selected = value; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); } }
            }

            private Rectangle Cell(int index)
            {
                int gap = boxed ? Theme.Px(3) : Theme.Px(6);
                int pad = boxed ? Theme.Px(3) : 0;
                int totalGap = gap * (labels.Length - 1) + pad * 2;
                int w = (Width - totalGap) / Math.Max(1, labels.Length);
                int x = pad + index * (w + gap);
                if (index == labels.Length - 1) w = Width - pad - x - 1;
                return new Rectangle(x, pad, w, Height - pad * 2 - 1);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                int hit = -1;
                for (int i = 0; i < labels.Length; i++) if (Cell(i).Contains(e.Location)) { hit = i; break; }
                if (hit != hovered) { hovered = hit; Invalidate(); }
                base.OnMouseMove(e);
            }

            protected override void OnMouseLeave(EventArgs e) { if (hovered != -1) { hovered = -1; Invalidate(); } base.OnMouseLeave(e); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (!Enabled) return;
                for (int i = 0; i < labels.Length; i++) if (Cell(i).Contains(e.Location)) { SelectedIndex = i; return; }
            }

            protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (boxed)
                {
                    using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(8)))
                    using (var brush = new SolidBrush(Theme.Field)) g.FillPath(brush, path);
                }
                for (int i = 0; i < labels.Length; i++)
                {
                    var r = Cell(i);
                    bool active = i == selected && Enabled;
                    int rad = boxed ? Theme.Px(6) : Math.Max(6, r.Height / 2);
                    Color fill = active ? Theme.Accent : (i == hovered && Enabled ? Theme.FieldHover : Theme.Field);
                    if (!boxed || active || (i == hovered && Enabled))
                        using (var path = Theme.Round(r, rad))
                        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                    Color fg = active ? Theme.OnAccent : (Enabled ? Theme.Ink : Theme.Muted);
                    TextRenderer.DrawText(g, labels[i], Font, r, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }

        // Ô bật/tắt nhanh cỡ lớn có biểu tượng + nhãn (kiểu Win11 Quick Settings).
        private sealed class QuickTile : Control
        {
            private readonly string glyph;
            private bool isChecked, hot;

            public QuickTile(string glyph, string text)
            {
                this.glyph = glyph;
                Text = text;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
                Cursor = Cursors.Hand;
                EventHandler repaint = (sender, e) => Invalidate();
                Theme.Changed += repaint;
                Disposed += (sender, e) => Theme.Changed -= repaint;
            }

            public bool Checked { get { return isChecked; } set { if (isChecked != value) { isChecked = value; Invalidate(); } } }

            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var rect = new Rectangle(0, 0, Width - 1, Height - 1);
                Color fill = isChecked ? (hot ? Theme.AccentDark : Theme.Accent) : (hot ? Theme.FieldHover : Theme.Field);
                using (var path = Theme.Round(rect, Theme.Px(8)))
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                Color fg = isChecked ? Theme.OnAccent : Theme.Ink;
                using (var iconFont = new Font("Segoe MDL2 Assets", 11.5f))
                    TextRenderer.DrawText(g, glyph, iconFont, new Rectangle(0, Theme.Px(8), Width, Theme.Px(22)), fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                using (var font = Theme.Font(8.5f, isChecked ? FontStyle.Bold : FontStyle.Regular))
                    TextRenderer.DrawText(g, Text, font, new Rectangle(Theme.Px(4), Theme.Px(32), Width - Theme.Px(8), Theme.Px(20)), fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        // Dòng tác vụ nhanh có biểu tượng, tiêu đề và gợi ý bên phải.
        private sealed class FlyoutRow : Control
        {
            private readonly string glyph;
            private string hint;
            private bool hot;

            public FlyoutRow(string glyph, string text, string hint)
            {
                this.glyph = glyph;
                this.hint = hint ?? "";
                Text = text;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
                Cursor = Cursors.Hand;
                EventHandler repaint = (sender, e) => Invalidate();
                Theme.Changed += repaint;
                Disposed += (sender, e) => Theme.Changed -= repaint;
            }

            public string Hint { get { return hint; } set { hint = value ?? ""; Invalidate(); } }
            private bool accentHighlight;
            public bool AccentHighlight { get { return accentHighlight; } set { if (accentHighlight != value) { accentHighlight = value; Invalidate(); } } }

            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (hot || accentHighlight)
                    using (var path = Theme.Round(new Rectangle(0, 1, Width - 1, Height - 3), Theme.Px(6)))
                    using (var brush = new SolidBrush(accentHighlight && !hot ? Theme.AccentTint : Theme.FieldHover)) g.FillPath(brush, path);
                Color iconFg = accentHighlight ? Theme.Accent : Theme.Muted;
                Color textFg = accentHighlight ? Theme.Accent : Theme.Ink;
                using (var iconFont = new Font("Segoe MDL2 Assets", 10f))
                    TextRenderer.DrawText(g, glyph, iconFont, new Rectangle(Theme.Px(8), 0, Theme.Px(20), Height), iconFg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                int hintW = hint.Length == 0 ? 0 : Theme.Px(95);
                using (var font = Theme.Font(9.2f, accentHighlight ? FontStyle.Bold : FontStyle.Regular))
                    TextRenderer.DrawText(g, Text, font, new Rectangle(Theme.Px(34), 0, Width - Theme.Px(40) - hintW, Height), textFg,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                if (hint.Length > 0)
                    TextRenderer.DrawText(g, hint, Theme.Font(8.2f, accentHighlight ? FontStyle.Bold : FontStyle.Regular),
                        new Rectangle(Width - hintW - Theme.Px(8), 0, hintW, Height), accentHighlight ? Theme.Accent : Theme.Muted,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // Nút chân 4 cột (biểu tượng phía trên, chữ nhỏ phía dưới).
        private sealed class FooterAction : Control
        {
            private readonly string glyph;
            private bool hot;

            public FooterAction(string glyph, string text)
            {
                this.glyph = glyph;
                Text = text;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
                Cursor = Cursors.Hand;
                EventHandler repaint = (sender, e) => Invalidate();
                Theme.Changed += repaint;
                Disposed += (sender, e) => Theme.Changed -= repaint;
            }

            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (hot && Enabled)
                    using (var path = Theme.Round(new Rectangle(Theme.Px(4), Theme.Px(2), Width - Theme.Px(8), Height - Theme.Px(4)), Theme.Px(6)))
                    using (var brush = new SolidBrush(Theme.FieldHover)) g.FillPath(brush, path);
                Color fg = Enabled ? Theme.Ink : Theme.Muted;
                using (var iconFont = new Font("Segoe MDL2 Assets", 11f))
                    TextRenderer.DrawText(g, glyph, iconFont, new Rectangle(0, Theme.Px(6), Width, Theme.Px(20)), fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Text, Theme.Font(8f), new Rectangle(2, Theme.Px(26), Width - 4, Theme.Px(18)), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private sealed class IconAction : Control
        {
            private string glyph;
            private bool hot;

            public IconAction(string glyph)
            {
                this.glyph = glyph;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
                Cursor = Cursors.Hand;
                EventHandler repaint = (sender, e) => Invalidate();
                Theme.Changed += repaint;
                Disposed += (sender, e) => Theme.Changed -= repaint;
            }

            public string Glyph { get { return glyph; } set { glyph = value; Invalidate(); } }
            protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Theme.Surface);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (hot)
                    using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(6)))
                    using (var brush = new SolidBrush(Theme.FieldHover)) g.FillPath(brush, path);
                using (var iconFont = new Font("Segoe MDL2 Assets", 10f))
                    TextRenderer.DrawText(g, glyph, iconFont, new Rectangle(0, 0, Width, Height), Theme.Ink,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }
}
