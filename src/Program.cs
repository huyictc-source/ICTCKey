using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace ICTCKey
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            try { RunApp(args); }
            catch (Exception ex)
            {
                try
                {
                    string log = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ictckey-crash.log");
                    System.IO.File.AppendAllText(log, DateTime.Now + "\n" + ex + "\n\n");
                }
                catch { }
                throw;
            }
        }

        private static void RunApp(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Action<object, EventArgs> logCrash = (sender, e) =>
            {
                try
                {
                    Exception ex = e is System.Threading.ThreadExceptionEventArgs ? ((System.Threading.ThreadExceptionEventArgs)(object)e).Exception : null;
                    string log = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ictckey-crash.log");
                    System.IO.File.AppendAllText(log, DateTime.Now + " UI-thread\n" + (ex != null ? ex.ToString() : e.ToString()) + "\n\n");
                }
                catch { }
            };
            Application.ThreadException += (sender, e) => logCrash(sender, e);
            if (args.Length == 1 && args[0] == "--check-ui")
            {
                using (var form = new MainWindow(Workspace.New(), false, true))
                {
                    form.Shown += (sender, e) => form.BeginInvoke(new Action(form.Close));
                    Application.Run(form);
                }
                return;
            }

            if (args.Length >= 2 && args[0] == "--shot")
            {
                using (var form = new MainWindow(Workspace.New(), false, true))
                {
                    int page = args.Length > 2 ? Int32.Parse(args[2]) : 0;
                    form.Shown += (sender, e) => form.BeginInvoke(new Action(() =>
                    {
                        if (args.Length > 3) Theme.SetMode(2);
                        form.ShowPage(page);
                        using (var bitmap = new Bitmap(form.Width, form.Height))
                        {
                            form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height));
                            bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                        }
                        form.Close();
                    }));
                    Application.Run(form);
                }
                return;
            }

            using (var identity = WindowsIdentity.GetCurrent())
            using (var instance = new Mutex(false, @"Local\ICTCKey." + identity.User.Value))
            {
                bool acquired;
                try { acquired = instance.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                {
                    MessageBox.Show("ICTC Key đang mở.", "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    var workspace = WorkspaceFiles.Load();
                    using (var form = new MainWindow(workspace, args.Contains("--tray"))) Application.Run(form);
                }
                catch (Exception error)
                {
                    MessageBox.Show(error.Message + "\n\n" + WorkspaceFiles.WorkspacePath, "ICTC Key",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }

    internal sealed class MainWindow : Form
    {
        private readonly Workspace workspace;
        private readonly Core core;
        private NotifyIcon tray;
        private ToolStripMenuItem trayViet, trayEn, trayPower;
        private bool allowShow = true, quitting, syncing;
        private static Icon vietIcon, englishIcon, offIcon;
        private readonly Label pageTitle = Caption("");
        private readonly NavButton[] navigation = new NavButton[10];
        private readonly Control[] pages = new Control[10];
        private Panel pageHost;
        private Control heading;
        private readonly string[] pageTitles = { "Gõ phím", "Phím tắt", "Gõ tắt", "Ứng dụng", "Chuyển mã", "Mẫu văn bản",
            "Rà soát văn bản", "Hệ sinh thái ICTC", "Hệ thống", "Thông tin" };
        private Segmented modeSwitch;
        private FlatToggle powerSwitch;        private readonly TextBox search = new TextBox();
        private readonly ComboBox scope = new ComboBox();
        private readonly ListView snippets = Grid("Tên mẫu", "Mã", "Nguồn");
        private readonly ListView links = Grid("Ứng dụng", "Địa chỉ", "Nguồn");
        private readonly TextBox preview = new TextBox { ReadOnly = true, Multiline = true, ScrollBars = ScrollBars.Vertical };
        private readonly Label previewLabel = Caption("Nội dung mẫu");
        private readonly Label status = new Label { AutoSize = true, AutoEllipsis = true };
        private readonly TextBox address = new TextBox();
        private readonly Button copyButton = ButtonFor("Sao chép mẫu", true);
        private readonly Button editButton = ButtonFor("Sửa");
        private readonly Button deleteButton = ButtonFor("Xóa");
        private readonly Button macroButton = ButtonFor("Thêm gõ tắt");
        private readonly Button openLinkButton = ButtonFor("Mở liên kết", true);
        private readonly Button removeLinkButton = ButtonFor("Xóa liên kết");
        private readonly Button fetchButton = ButtonFor("Cập nhật danh mục", true);
        private readonly Button clearSharedButton = ButtonFor("Gỡ danh mục");
        private readonly Button loadSharedButton = ButtonFor("Nạp tệp dùng chung");

        public MainWindow(Workspace workspace, bool startHidden = false, bool previewOnly = false)
        {
            this.workspace = workspace;
            core = new Core(previewOnly);
            Theme.SetMode(core.Settings.ThemeMode);
            allowShow = !startHidden;
            Theme.StyleInput(search);
            Theme.StyleInput(address);
            Theme.StyleInput(preview);
            Theme.StyleCombo(scope);
            Text = "ICTC Key";
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1030, 690);
            MinimumSize = new Size(765, 535);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            Theme.Track(this, Role.Page);
            Theme.Changed += (sender, args) => { Theme.StyleTitleBar(this); Invalidate(true); };
            HandleCreated += (sender, args) => Theme.StyleTitleBar(this);
            using (var icon = Assembly.GetExecutingAssembly().GetManifestResourceStream("ICTCKey.Icon"))
                Icon = new Icon(icon);

            BuildShell();
            if (!previewOnly) BuildTray();
            RefreshSnippets();
            RefreshLinks();
            ShowCatalogStatus();
            Shown += (sender, args) =>
            {
                var work = Screen.FromControl(this).WorkingArea;
                MinimumSize = new Size(Math.Min(ScalePixels(750), work.Width), Math.Min(ScalePixels(510), work.Height));
                Size = new Size(Math.Min(ScalePixels(1040), work.Width), Math.Min(ScalePixels(700), work.Height));
                Location = new Point(work.Left + (work.Width - Width) / 2, work.Top + (work.Height - Height) / 2);
                RefreshSnippets();
            };
            search.TextChanged += (sender, args) => RefreshSnippets();
            search.KeyDown += (sender, args) =>
            {
                if (args.KeyCode != Keys.Enter) return;
                args.SuppressKeyPress = true;
                if (snippets.SelectedItems.Count == 1) Run(CopySnippet);
            };
            scope.SelectedIndexChanged += (sender, args) => RefreshSnippets();
            snippets.SelectedIndexChanged += (sender, args) => UpdatePreview();
            snippets.DoubleClick += (sender, args) => Run(CopySnippet);
            links.SelectedIndexChanged += (sender, args) => UpdateLinkActions();
            links.DoubleClick += (sender, args) => Run(OpenSelectedLink);
            KeyPreview = true;
            KeyDown += (sender, args) =>
            {
                if (!args.Control || args.KeyCode != Keys.F) return;
                SelectPage(5);
                search.Focus();
                search.SelectAll();
                args.SuppressKeyPress = true;
            };
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!allowShow && !IsHandleCreated) CreateHandle();
            base.SetVisibleCore(allowShow && value);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!quitting && e.CloseReason == CloseReason.UserClosing && tray != null &&
                core.Settings.CloseToTray && core.Hook.Running)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            if (disposing) core.Dispose();
            base.Dispose(disposing);
        }

        private static Icon DrawIcon(Color fill, string letter)
        {
            using (var bitmap = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    var rect = new Rectangle(1, 1, 30, 30);
                    // Gradient 3 điểm: highlight trên + màu chính + bóng tối dưới
                    Color top = Color.FromArgb(
                        Math.Min(255, fill.R + 50),
                        Math.Min(255, fill.G + 42),
                        Math.Min(255, fill.B + 36));
                    Color mid = fill;
                    Color bot = Color.FromArgb(
                        Math.Max(0, fill.R - 40),
                        Math.Max(0, fill.G - 36),
                        Math.Max(0, fill.B - 28));
                    using (var path = Theme.Round(rect, 9))
                    {
                        using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(
                            rect, top, bot, System.Drawing.Drawing2D.LinearGradientMode.Vertical))
                        {
                            // Blend 3 điểm
                            var cb = new System.Drawing.Drawing2D.ColorBlend(3);
                            cb.Colors = new[] { top, mid, bot };
                            cb.Positions = new[] { 0f, 0.45f, 1f };
                            brush.InterpolationColors = cb;
                            g.FillPath(brush, path);
                        }
                        // Viền ngoài tối
                        using (var pen = new Pen(Color.FromArgb(60, 0, 0, 0), 1.2f))
                            g.DrawPath(pen, path);
                    }
                    // Viền trong sáng (glass highlight ở trên)
                    using (var innerPath = Theme.Round(new Rectangle(3, 3, 25, 12), 7))
                    using (var hilight = new System.Drawing.Drawing2D.LinearGradientBrush(
                        new Rectangle(3, 3, 25, 12),
                        Color.FromArgb(80, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255),
                        System.Drawing.Drawing2D.LinearGradientMode.Vertical))
                        g.FillPath(hilight, innerPath);
                    // Chữ với shadow
                    using (var font = new Font("Segoe UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
                    {
                        TextRenderer.DrawText(g, letter, font, new Rectangle(1, 2, 32, 32), Color.FromArgb(70, 0, 0, 0),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, letter, font, new Rectangle(0, 1, 32, 32), Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    }
                }
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }

        // Phím tắt toàn cục: Win+Shift+I mở/focus cửa sổ ICTC Key.
        private const int HotkeyId = 0x4943; // 'IC'
        private const int ModWin = 8, ModShift = 4;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, int mods, int vk);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(Handle, HotkeyId, ModWin | ModShift, (int)Keys.I);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            UnregisterHotKey(Handle, HotkeyId);
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            // WM_HOTKEY = 0x0312
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HotkeyId) ShowWindow();
            base.WndProc(ref m);
        }

        private void BuildTray()
        {
            if (vietIcon == null)
            {
                vietIcon = DrawIcon(Theme.Accent, "V");
                englishIcon = DrawIcon(Theme.Warm, "E");
                offIcon = DrawIcon(Color.FromArgb(148, 156, 170), "V");
            }
            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Segoe UI", 9.5f) };
            menu.Items.Add("Mở ICTC Key", null, (sender, args) => ShowWindow());
            menu.Items.Add(new ToolStripSeparator());
            trayViet = new ToolStripMenuItem("Tiếng Việt", null, (sender, args) => core.Hook.SetVietnamese(true));
            trayEn = new ToolStripMenuItem("Tiếng Anh", null, (sender, args) => core.Hook.SetVietnamese(false));
            trayPower = new ToolStripMenuItem("Bật bộ gõ", null, (sender, args) => core.SetPower(!core.Running));
            menu.Items.Add(trayViet);
            menu.Items.Add(trayEn);
            menu.Items.Add(trayPower);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Thoát", null, (sender, args) => { quitting = true; tray.Visible = false; Close(); });
            tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true, Icon = vietIcon, Text = "ICTC Key" };
            tray.MouseClick += (sender, args) =>
            {
                if (args.Button == MouseButtons.Left && core.Hook.Running) core.Hook.Toggle();
            };
            tray.DoubleClick += (sender, args) => ShowWindow();
            core.StateChanged += (sender, args) => RefreshTray();
            core.Hook.ConvertRequested += (sender, args) =>
                tray.ShowBalloonTip(1500, "ICTC Key", ConvertPage.ConvertClipboard(core) ? "Đã chuyển mã nội dung clipboard." : "Clipboard không có văn bản.", ToolTipIcon.Info);
            RefreshTray();
        }

        private void RefreshTray()
        {
            if (tray == null) return;
            bool running = core.Hook.Running, viet = core.Hook.Vietnamese;
            tray.Icon = !running ? offIcon : viet ? vietIcon : englishIcon;
            tray.Text = "ICTC Key · " + (!running ? "đang tắt" : viet ? "Tiếng Việt" : "Tiếng Anh");
            trayViet.Checked = running && viet;
            trayEn.Checked = running && !viet;
            trayViet.Enabled = trayEn.Enabled = running;
            trayPower.Text = running ? "Tắt bộ gõ" : "Bật bộ gõ";
        }

        private void ShowWindow()
        {
            allowShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private Label BarCaption(string text)
        {
            var label = Caption(text);
            Theme.Track(label, Role.Muted);
            label.Margin = Padding.Empty;
            label.AutoSize = true;
            return label;
        }

        private Control BuildTopBar()
        {
            var binder = new Binder(core);
            // Bar cao hơn, có separator dưới
            var bar = new Panel { Dock = DockStyle.Top, Margin = Padding.Empty };
            Theme.Track(bar, Role.Surface);
            bar.Paint += (sender, e) =>
            {
                // Separator 1px dưới cùng
                using (var pen = new Pen(Theme.Line))
                    e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
            };
            Theme.Changed += (sender, args) => bar.Invalidate();

            modeSwitch = new Segmented("V", "E") { SelectedIndex = 0, Font = Theme.Font(11, FontStyle.Bold) };
            modeSwitch.ActiveColors = new[] { Theme.Accent, Theme.Warm };
            Theme.Changed += (sender, args) => modeSwitch.ActiveColors = new[] { Theme.Accent, Theme.Warm };
            modeSwitch.SelectedChanged += (sender, args) =>
            {
                if (!syncing && modeSwitch.SelectedIndex >= 0) core.Hook.SetVietnamese(modeSwitch.SelectedIndex == 0);
            };
            var encoding = binder.Combo(new[] { "Unicode dựng sẵn", "Unicode tổ hợp" },
                () => core.Settings.Decomposed ? 1 : 0, i => core.Settings.Decomposed = i == 1);
            var method = binder.Combo(new[] { "Telex", "VNI", "Telex đơn giản" },
                () => core.Settings.Method, i => core.Settings.Method = i);
            powerSwitch = new FlatToggle { Text = "Bộ gõ", Font = Font, FitText = true };
            powerSwitch.CheckedChanged += (sender, args) => { if (!syncing) core.SetPower(powerSwitch.Checked); };

            var cap1 = BarCaption("Bật / Tắt");
            var cap2 = BarCaption("Bảng mã");
            var cap3 = BarCaption("Kiểu gõ");
            bar.Controls.AddRange(new Control[] { cap1, cap2, cap3, modeSwitch, encoding, method, powerSwitch });

            Action layout = () =>
            {
                int pad  = ScalePixels(20);
                int gap  = ScalePixels(16);
                int capH = ScalePixels(18);   // chiều cao caption
                int capY = ScalePixels(14);   // y caption
                int ctrlY= ScalePixels(38);   // y điều khiển
                int segW = ScalePixels(120), segH = ScalePixels(38);
                int comboH = encoding.Height;
                bar.Height = ctrlY + segH + ScalePixels(16); // tự điều chỉnh chiều cao bar

                powerSwitch.Size = powerSwitch.GetPreferredSize(Size.Empty);
                int free = bar.ClientSize.Width - pad * 2 - segW - powerSwitch.Width - gap * 3;
                int comboW = Math.Max(ScalePixels(130), free / 2);

                // V/E switch
                modeSwitch.SetBounds(pad, ctrlY, segW, segH);
                cap1.SetBounds(pad, capY, segW, capH);

                // Bảng mã
                int x = pad + segW + gap;
                encoding.SetBounds(x, ctrlY + (segH - comboH) / 2, comboW, comboH);
                cap2.SetBounds(x, capY, comboW, capH);

                // Kiểu gõ
                x += comboW + gap;
                method.SetBounds(x, ctrlY + (segH - comboH) / 2, comboW, comboH);
                cap3.SetBounds(x, capY, comboW, capH);

                // Bộ gõ toggle — canh phải
                powerSwitch.Location = new Point(
                    bar.ClientSize.Width - pad - powerSwitch.Width,
                    ctrlY + (segH - powerSwitch.Height) / 2);
            };
            bar.Resize  += (sender, args) => layout();
            bar.HandleCreated += (sender, args) => layout();
            core.StateChanged += (sender, args) => SyncTopBar();
            SyncTopBar();
            return bar;
        }
        private void SyncTopBar()
        {
            if (modeSwitch == null) return;
            syncing = true;
            modeSwitch.Enabled = core.Running;
            modeSwitch.SelectedIndex = core.Hook.Vietnamese ? 0 : 1;
            powerSwitch.Checked = core.Running;
            syncing = false;
        }

        private void BuildShell()
        {
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(root);
            root.Controls.Add(BuildTopBar(), 0, 0);

            var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.Controls.Add(shell, 0, 1);

            var sidebar = Rows(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -1);
            sidebar.Padding = new Padding(10, 12, 6, 0);
            sidebar.Margin = Padding.Empty;
            string[] glyphs = { "\uE765", "\uE945", "\uE70F", "\uE71D", "\uE8AB", "\uE8A5", "\uE721", "\uE774", "\uE713", "\uE946" };
            for (int i = 0; i < pageTitles.Length; i++)
            {
                int index = i;
                var button = new NavButton(glyphs[i], pageTitles[i]) { Dock = DockStyle.Fill };
                if (i == 5 || i == 8) button.Margin = new Padding(0, 12, 0, 1);
                button.Click += (sender, args) => SelectPage(index);
                navigation[i] = button;
                sidebar.Controls.Add(button, 0, i);
            }
            shell.Controls.Add(sidebar, 0, 0);
            shell.Resize += (sender, args) =>
                shell.ColumnStyles[0].Width = Math.Min(ScalePixels(196), shell.ClientSize.Width * .27f);

            var workspace = Rows(0, -1, 0);
            workspace.Padding = new Padding(6, 12, 14, 8);
            pageTitle.Font = Theme.Font(19, FontStyle.Bold);
            pageTitle.Margin = new Padding(2, 0, 8, 12);
            heading = pageTitle;
            workspace.Controls.Add(pageTitle, 0, 0);
            var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            pageHost = content;
            pages[0] = new TypingPage(core);
            pages[1] = new HotkeyPage(core);
            pages[2] = new MacroPage(core);
            pages[3] = new AppsPage(core);
            pages[4] = new ConvertPage(core);
            pages[8] = new SystemPage(core);
            pages[9] = new AboutPage(core);
            // Trang nặng (Mẫu văn bản, Rà soát, Hệ sinh thái) dựng lười khi mở lần đầu.
            foreach (Control page in pages) if (page != null) content.Controls.Add(page);
            workspace.Controls.Add(content, 0, 1);
            Theme.Track(status, Role.Muted);
            status.AutoSize = false;
            status.Dock = DockStyle.Fill;
            status.MinimumSize = new Size(0, TextRenderer.MeasureText("Ag", Font).Height + 3);
            status.Margin = new Padding(2, 8, 0, 0);
            status.AccessibleName = "Trạng thái danh mục";
            workspace.Controls.Add(status, 0, 2);
            shell.Controls.Add(workspace, 1, 0);
            SelectPage(0);
        }

        internal void ShowPage(int index) { SelectPage(index); }

        private void EnsurePage(int index)
        {
            if (pages[index] != null) return;
            switch (index)
            {
                case 5: pages[5] = BuildSnippets(); break;
                case 6: pages[6] = new ReviewPanel(); break;
                case 7: pages[7] = BuildIntegration(); break;
            }
            if (pages[index] == null) return;
            pages[index].Visible = false;
            if (pageHost != null) pageHost.Controls.Add(pages[index]);
        }

        private void SelectPage(int index)
        {
            EnsurePage(index);
            for (int i = 0; i < pages.Length; i++)
            {
                if (pages[i] != null) pages[i].Visible = i == index;
                navigation[i].Selected = i == index;
            }
            pageTitle.Text = pageTitles[index];
            bool own = index >= 5 && index <= 7;
            pageTitle.Visible = own && index != 5 ? true : own;
            status.Visible = index == 5 || index == 7;
            pages[index].BringToFront();
        }
        private Control BuildSnippets()
        {
            var page = Rows(0, 0, -1);
            search.AccessibleName = "Tìm mẫu";
            // AutoComplete: gợi ý tên mẫu và mã khi gõ
            search.AutoCompleteMode   = AutoCompleteMode.SuggestAppend;
            search.AutoCompleteSource = AutoCompleteSource.CustomSource;
            scope.DropDownStyle = ComboBoxStyle.DropDownList;
            scope.Width = TextRenderer.MeasureText("Tất cả nguồn", Font).Width + SystemInformation.VerticalScrollBarWidth + 14;
            scope.AccessibleName = "Nguồn mẫu";
            scope.Items.AddRange(new object[] { "Tất cả nguồn", "Cá nhân", "Dùng chung" });
            scope.SelectedIndex = 0;
            var filter = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, RowCount = 1 };
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            search.Dock = DockStyle.Fill;
            filter.Controls.Add(Caption("Tìm mẫu"), 0, 0);
            filter.Controls.Add(search, 1, 0);
            filter.Controls.Add(scope, 2, 0);
            page.Controls.Add(filter, 0, 0);
            copyButton.Click += (sender, args) => Run(CopySnippet);
            editButton.Click += (sender, args) => Run(() => EditSnippet(SelectedSnippet()));
            deleteButton.Click += (sender, args) => Run(DeleteSnippet);
            macroButton.Click += async (sender, args) => await AddSnippetMacro();
            page.Controls.Add(Bar(ActionButton("Thêm mẫu", () => EditSnippet(null)), editButton, deleteButton,
                ActionButton("Nhập JSON", ImportPersonal), ActionButton("Xuất JSON", ExportPersonal)), 0, 1);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2 };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            snippets.AccessibleName = "Danh sách mẫu";
            split.Controls.Add(snippets, 0, 0);
            var details = Rows(0, -1, 0);
            details.Padding = new Padding(12);
            Theme.Track(details, Role.Surface);
            details.Controls.Add(previewLabel, 0, 0);
            preview.Dock = DockStyle.Fill;
            preview.AccessibleName = "Nội dung mẫu";
            details.Controls.Add(preview, 0, 1);
            details.Controls.Add(Bar(copyButton, macroButton), 0, 2);
            split.Controls.Add(details, 1, 0);
            page.Controls.Add(split, 0, 2);
            return page;
        }

        private Control BuildIntegration()
        {
            // ---- Layout: card danh mục dùng chung + danh sách liên kết ----
            var page = Rows(0, 0, -1);
            page.Padding = new Padding(0, 2, 0, 0);
            Theme.Track(page, Role.Page);

            // --- Phần 1: Danh mục dùng chung ---
            var section1 = new Label { Text = "Danh mục dùng chung", AutoSize = true,
                Font = Theme.Font(9.5f, FontStyle.Bold), Margin = new Padding(2, 4, 0, 6) };
            Theme.Track(section1, Role.Muted);
            page.Controls.Add(section1, 0, 0);

            // Card danh mục: địa chỉ HTTPS + nút
            var catalogCard = new SurfaceBox { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14, 12, 14, 12) };
            Theme.Track(catalogCard, Role.Surface);

            var catalogLayout = Rows(0, 0, 0);
            catalogLayout.Padding = Padding.Empty;
            Theme.Track(catalogLayout, Role.Surface);

            var addrLabel = Caption("Địa chỉ HTTPS của tệp danh mục JSON (tối đa 1 MB, 500 mẫu, 100 liên kết)");
            addrLabel.Margin = new Padding(0, 0, 0, 4);
            Theme.Track(addrLabel, Role.Muted);
            catalogLayout.Controls.Add(addrLabel, 0, 0);

            address.AccessibleName = "Địa chỉ HTTPS của danh mục dùng chung";
            address.Text = workspace.SharedSource ?? "";
            address.Font = Theme.Font(10f);
            var addrPanel = new Panel { Dock = DockStyle.Top, Height = (int)Math.Round(34 * Theme.Scale), Margin = new Padding(0, 0, 0, 8) };
            Theme.Track(addrPanel, Role.Input);
            addrPanel.Paint += (sender, e) => {
                using (var pen = new System.Drawing.Pen(Theme.Line))
                    e.Graphics.DrawRectangle(pen, 0, 0, addrPanel.Width - 1, addrPanel.Height - 1);
            };
            address.Dock = DockStyle.Fill;
            addrPanel.Controls.Add(address);
            catalogLayout.Controls.Add(addrPanel, 0, 1);

            fetchButton.Click += FetchCatalog;
            loadSharedButton.Click += (sender, args) => Run(LoadSharedFile);
            clearSharedButton.Click += (sender, args) => Run(ClearCatalog);
            catalogLayout.Controls.Add(Bar(fetchButton, loadSharedButton, clearSharedButton), 0, 2);

            catalogCard.Controls.Add(catalogLayout);
            page.Controls.Add(catalogCard, 0, 1);

            // --- Phần 2: Danh sách liên kết ---
            var linksLayout = Rows(0, 0, -1);
            linksLayout.Padding = new Padding(0, 10, 0, 0);
            Theme.Track(linksLayout, Role.Page);

            var section2 = new Label { Text = "Liên kết ứng dụng", AutoSize = true,
                Font = Theme.Font(9.5f, FontStyle.Bold), Margin = new Padding(2, 0, 0, 6) };
            Theme.Track(section2, Role.Muted);
            linksLayout.Controls.Add(section2, 0, 0);

            openLinkButton.Click += (sender, args) => Run(OpenSelectedLink);
            removeLinkButton.Click += (sender, args) => Run(RemoveLink);
            linksLayout.Controls.Add(Bar(openLinkButton, ActionButton("Thêm liên kết", AddLink), removeLinkButton), 0, 1);

            links.AccessibleName = "Danh sách liên kết";
            linksLayout.Controls.Add(links, 0, 2);
            page.Controls.Add(linksLayout, 0, 2);

            return page;
        }

        // Tính điểm tìm kiếm mờ: +3 khớp đầu tiêu đề, +2 khớp trong tiêu đề, +1 khớp bất kỳ.
        // Trả về -1 nếu không khớp gì cả. Dùng khi query dài >= 2 ký tự.
        private static int FuzzyScore(string query, string title, string haystack)
        {
            if (haystack.Contains(query)) return title.StartsWith(query) ? 3 : title.Contains(query) ? 2 : 1;
            // Thử khớp theo subsequence (các ký tự xuất hiện theo thứ tự)
            int qi = 0;
            foreach (char c in haystack) { if (qi < query.Length && c == query[qi]) qi++; }
            if (qi < query.Length) return -1;
            return title.StartsWith(query[0].ToString()) ? 1 : 0;
        }

        private void RefreshSnippets(Snippet target = null)
        {
            var previous = target ?? SelectedSnippet();
            string query = WorkspaceFiles.SearchKey(search.Text.Trim());
            bool fuzzy = query.Length >= 2;
            snippets.BeginUpdate();
            snippets.Items.Clear();
            var source = workspace.Personal.Snippets.Select(item => new { Item = item, Shared = false })
                .Concat(workspace.Shared.Snippets.Select(item => new { Item = item, Shared = true }))
                .Where(entry => (scope.SelectedIndex != 1 || !entry.Shared) && (scope.SelectedIndex != 2 || entry.Shared));
            IEnumerable<dynamic> records;
            if (string.IsNullOrEmpty(query))
            {
                records = source.OrderBy(entry => entry.Item.Title,
                    StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true));
            }
            else if (!fuzzy)
            {
                records = source
                    .Where(entry => WorkspaceFiles.SearchKey(entry.Item.Title + " " + entry.Item.Group + " " +
                        entry.Item.Alias + " " + entry.Item.Body).Contains(query))
                    .OrderBy(entry => entry.Item.Title,
                        StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true));
            }
            else
            {
                // Tìm kiếm mờ: lọc theo điểm >= 0, sắp xếp điểm giảm dần
                records = source
                    .Select(entry =>
                    {
                        string hay = WorkspaceFiles.SearchKey(entry.Item.Title + " " + entry.Item.Group + " " +
                            entry.Item.Alias + " " + entry.Item.Body);
                        int score = FuzzyScore(query,
                            WorkspaceFiles.SearchKey(entry.Item.Title ?? ""), hay);
                        return new { entry.Item, entry.Shared, Score = score };
                    })
                    .Where(entry => entry.Score >= 0)
                    .OrderByDescending(entry => entry.Score)
                    .ThenBy(entry => entry.Item.Title,
                        StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true));
            }
            foreach (var row in records)
            {
                string title = (string)row.Item.Title;
                string alias = (string)(row.Item.Alias ?? "");
                bool shared = (bool)row.Shared;
                var lv = new ListViewItem(new string[] { title, alias,
                    shared ? "Dùng chung" : "Cá nhân" }) { Tag = row.Item, ToolTipText = title };
                if (row.Item == previous) lv.Selected = true;
                snippets.Items.Add(lv);
            }
            if (snippets.SelectedItems.Count == 0 && snippets.Items.Count > 0) snippets.Items[0].Selected = true;
            snippets.EndUpdate();
            // Cập nhật AutoComplete từ danh sách hiện tại
            var ac = new AutoCompleteStringCollection();
            foreach (ListViewItem lv in snippets.Items)
            {
                ac.Add(lv.Text); // tên mẫu
                if (!string.IsNullOrEmpty(lv.SubItems[1].Text)) ac.Add(lv.SubItems[1].Text); // mã
            }
            search.AutoCompleteCustomSource = ac;
            UpdatePreview();
        }

        private Snippet SelectedSnippet()
        {
            return snippets.SelectedItems.Count == 0 ? null : (Snippet)snippets.SelectedItems[0].Tag;
        }

        private Shortcut SelectedLink()
        {
            return links.SelectedItems.Count == 0 ? null : (Shortcut)links.SelectedItems[0].Tag;
        }

        private void UpdatePreview()
        {
            var item = SelectedSnippet();
            preview.Text = item == null ? "" : item.Body.Replace("\r\n", "\n").Replace("\n", "\r\n");
            copyButton.Enabled = item != null;
            macroButton.Enabled = item != null;
            previewLabel.Text = item == null || String.IsNullOrWhiteSpace(item.Group) ? "Nội dung mẫu" : "Nhóm · " + item.Group;
            editButton.Enabled = deleteButton.Enabled = item != null && workspace.Personal.Snippets.Contains(item);
        }

        private void CopySnippet()
        {
            var item = SelectedSnippet();
            if (item == null) return;
            string body = FillSnippet(item);
            if (body == null) return;
            Clipboard.SetDataObject(body, true, 5, 100);
            status.Text = "Đã sao chép “" + item.Title + "”.";
        }

        private string FillSnippet(Snippet item)
        {
            var fields = WorkspaceFiles.Fields(item.Body);
            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            if (fields.Length > 0)
            {
                using (var dialog = new FieldsDialog("Điền thông tin mẫu", "Sao chép", fields, new string[fields.Length], -1))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                    for (int i = 0; i < fields.Length; i++) values.Add(fields[i], dialog.Value(i));
                }
            }
            return WorkspaceFiles.Render(item.Body, values);
        }

        private async System.Threading.Tasks.Task AddSnippetMacro()
        {
            var item = SelectedSnippet();
            if (item == null) return;
            string alias = new string(WorkspaceFiles.SearchKey(item.Alias).Where(Char.IsLetterOrDigit).Take(32).ToArray());
            using (var dialog = new FieldsDialog("Thêm mã gõ tắt", "Thêm mã",
                new[] { "Mã gõ tắt" }, new[] { alias }, -1))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string body = FillSnippet(item);
                    if (body == null) return;
                    string key = dialog.Value(0).Trim();
                    await System.Threading.Tasks.Task.Yield();
                    core.AddMacro(key, body);
                    if (!IsDisposed) status.Text = "Đã thêm mã gõ tắt “" + key + "”.";
                }
                catch (Exception error) { if (!IsDisposed) ShowError(error); }
            }
        }

        private void EditSnippet(Snippet item)
        {
            if (item != null && !workspace.Personal.Snippets.Contains(item)) return;
            var values = item == null ? new string[4] : new[] { item.Title, item.Group, item.Alias, item.Body };
            using (var dialog = new FieldsDialog(item == null ? "Thêm mẫu" : "Sửa mẫu", "Lưu mẫu",
                new[] { "Tên mẫu", "Nhóm", "Mã tìm nhanh", "Nội dung · dùng {{tên trường}} để hỏi khi sao chép" }, values, 3))
            {
                while (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    var updated = new Snippet { Id = item == null ? Guid.NewGuid().ToString("N") : item.Id,
                        Title = dialog.Value(0).Trim(), Group = dialog.Value(1).Trim(), Alias = dialog.Value(2).Trim(),
                        Body = dialog.Value(3) };
                    var next = CopyPersonal();
                    if (item != null) next.Snippets[next.Snippets.IndexOf(item)] = updated;
                    else next.Snippets.Add(updated);
                    try { Commit(next, workspace.Shared, workspace.SharedSource); }
                    catch (Exception error) { ShowError(error); continue; }
                    if (scope.SelectedIndex == 2) scope.SelectedIndex = 1;
                    search.Clear();
                    RefreshSnippets(updated);
                    status.Text = "Đã lưu “" + updated.Title + "”.";
                    break;
                }
            }
        }

        private void DeleteSnippet()
        {
            var item = SelectedSnippet();
            if (item == null || !workspace.Personal.Snippets.Contains(item) || !Confirm("Xóa mẫu “" + item.Title + "”?")) return;
            var next = CopyPersonal();
            next.Snippets.Remove(item);
            Commit(next, workspace.Shared, workspace.SharedSource);
            RefreshSnippets();
            status.Text = "Đã xóa mẫu.";
        }

        private void ImportPersonal()
        {
            string path = ChooseCatalog();
            if (path == null) return;
            var incoming = WorkspaceFiles.Import(path);
            var next = CopyPersonal();
            var ids = new HashSet<string>(next.Snippets.Select(item => item.Id), StringComparer.OrdinalIgnoreCase);
            var urls = new HashSet<Uri>(next.Links.Select(item => WorkspaceFiles.HttpsUri(item.Url)));
            var newSnippets = incoming.Snippets.Where(item => ids.Add(item.Id)).ToList();
            var newLinks = incoming.Links.Where(item => urls.Add(WorkspaceFiles.HttpsUri(item.Url))).ToList();
            next.Snippets.AddRange(newSnippets);
            next.Links.AddRange(newLinks);
            Commit(next, workspace.Shared, workspace.SharedSource);
            RefreshSnippets();
            RefreshLinks();
            status.Text = String.Format("Đã nhập {0} mẫu, {1} liên kết. Bỏ qua {2} mục trùng.",
                newSnippets.Count, newLinks.Count, incoming.Snippets.Count + incoming.Links.Count - newSnippets.Count - newLinks.Count);
        }

        private void ExportPersonal()
        {
            using (var dialog = new SaveFileDialog { Filter = "Danh mục JSON (*.json)|*.json", FileName = "ictc-key-ca-nhan.json" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                WorkspaceFiles.Export(dialog.FileName, workspace.Personal);
                status.Text = "Đã xuất danh mục cá nhân.";
            }
        }

        private void RefreshLinks()
        {
            links.BeginUpdate();
            links.Items.Clear();
            foreach (var item in workspace.Personal.Links) AddLinkRow(item, "Cá nhân");
            foreach (var item in workspace.Shared.Links) AddLinkRow(item, "Dùng chung");
            links.EndUpdate();
            UpdateLinkActions();
        }

        private void AddLinkRow(Shortcut item, string origin)
        {
            links.Items.Add(new ListViewItem(new[] { item.Name, item.Url, origin }) { Tag = item });
        }

        private void UpdateLinkActions()
        {
            var item = SelectedLink();
            openLinkButton.Enabled = item != null;
            removeLinkButton.Enabled = item != null && workspace.Personal.Links.Contains(item);
        }

        private void AddLink()
        {
            using (var dialog = new FieldsDialog("Thêm liên kết ICTC", "Lưu liên kết",
                new[] { "Tên ứng dụng", "Địa chỉ HTTPS" }, new string[2], -1))
            {
                while (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        var url = WorkspaceFiles.HttpsUri(dialog.Value(1).Trim());
                        var next = CopyPersonal();
                        if (next.Links.Any(item => WorkspaceFiles.HttpsUri(item.Url).Equals(url)))
                            throw new InvalidDataException("Địa chỉ này đã có trong liên kết cá nhân.");
                        next.Links.Add(new Shortcut { Name = dialog.Value(0).Trim(), Url = url.AbsoluteUri });
                        Commit(next, workspace.Shared, workspace.SharedSource);
                    }
                    catch (Exception error) { ShowError(error); continue; }
                    RefreshLinks();
                    status.Text = "Đã lưu liên kết.";
                    break;
                }
            }
        }

        private void RemoveLink()
        {
            var item = SelectedLink();
            if (item == null || !workspace.Personal.Links.Contains(item) || !Confirm("Xóa liên kết “" + item.Name + "”?")) return;
            var next = CopyPersonal();
            next.Links.Remove(item);
            Commit(next, workspace.Shared, workspace.SharedSource);
            RefreshLinks();
            status.Text = "Đã xóa liên kết.";
        }

        private void OpenSelectedLink()
        {
            var item = SelectedLink();
            if (item != null) OpenUrl(item.Url);
        }

        private static void OpenUrl(string url)
        {
            Process.Start(new ProcessStartInfo(WorkspaceFiles.HttpsUri(url).AbsoluteUri) { UseShellExecute = true });
        }

        private async void FetchCatalog(object sender, EventArgs args)
        {
            string url = address.Text.Trim();
            fetchButton.Enabled = clearSharedButton.Enabled = loadSharedButton.Enabled = address.Enabled = false;
            status.Text = "Đang tải danh mục ICTC…";
            try
            {
                var catalog = await WorkspaceFiles.Fetch(url);
                if (IsDisposed) return;
                ApplyCatalog(catalog, url);
            }
            catch (Exception error)
            {
                if (IsDisposed) return;
                status.Text = "Chưa cập nhật danh mục.";
                ShowError(error);
            }
            finally
            {
                if (!IsDisposed)
                    fetchButton.Enabled = clearSharedButton.Enabled = loadSharedButton.Enabled = address.Enabled = true;
            }
        }

        private void LoadSharedFile()
        {
            string path = ChooseCatalog();
            if (path != null) ApplyCatalog(WorkspaceFiles.Import(path), "");
        }

        private void ClearCatalog()
        {
            if (Confirm("Gỡ danh mục dùng chung khỏi máy này?")) ApplyCatalog(Catalog.Empty(), "");
        }

        private void ApplyCatalog(Catalog catalog, string source)
        {
            Commit(workspace.Personal, catalog, source);
            address.Text = source;
            RefreshSnippets();
            RefreshLinks();
            ShowCatalogStatus();
        }

        private void ShowCatalogStatus()
        {
            status.Text = String.Format("Danh mục dùng chung · {0} mẫu · {1} liên kết",
                workspace.Shared.Snippets.Count, workspace.Shared.Links.Count);
        }

        private static Catalog CopyCatalog(Catalog catalog)
        {
            return new Catalog { Version = 1, Snippets = catalog.Snippets.ToList(), Links = catalog.Links.ToList() };
        }

        private Catalog CopyPersonal() { return CopyCatalog(workspace.Personal); }

        private void Commit(Catalog personal, Catalog shared, string source)
        {
            WorkspaceFiles.Save(new Workspace { Version = 1, Personal = personal, Shared = shared, SharedSource = source });
            workspace.Personal = personal;
            workspace.Shared = shared;
            workspace.SharedSource = source;
        }

        private string ChooseCatalog()
        {
            using (var dialog = new OpenFileDialog { Filter = "Danh mục JSON (*.json)|*.json" })
                return dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
        }

        private bool Confirm(string message)
        {
            return MessageBox.Show(this, message, "ICTC Key", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void Run(Action action)
        {
            try { action(); }
            catch (Exception error) { ShowError(error); }
        }

        private void ShowError(Exception error)
        {
            MessageBox.Show(this, error.Message, "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private int ScalePixels(int value)
        {
            return (int)Math.Round(value * CurrentAutoScaleDimensions.Width / 96f);
        }

        private Button ActionButton(string title, Action action)
        {
            var button = ButtonFor(title);
            button.Click += (sender, args) => Run(action);
            return button;
        }

        internal static Button ButtonFor(string title, bool primary = false)
        {
            return new FlatButton(title, primary);
        }

        internal static Label Caption(string title)
        {
            return Theme.Track(new Label { Text = title, AutoSize = true, Margin = new Padding(0, 6, 9, 0) }, Role.Ink);
        }

        internal static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 2, 0, 4) };
            bar.Controls.AddRange(controls);
            return bar;
        }

        internal static Control Card(string title, params Control[] children)
        {
            var card = Rows(Enumerable.Repeat(0, children.Length + 1).ToArray());
            Theme.Track(card, Role.Surface);
            card.AutoSize = true;
            card.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            card.Padding = new Padding(18, 14, 18, 12);
            card.Margin = new Padding(0, 0, 10, 10);
            var caption = Caption(title);
            caption.Font = new Font("Segoe UI", 11, FontStyle.Bold);
            caption.Margin = new Padding(0, 0, 0, 8);
            card.Controls.Add(caption, 0, 0);
            for (int i = 0; i < children.Length; i++) card.Controls.Add(children[i], 0, i + 1);
            return card;
        }

        internal static TableLayoutPanel Rows(params int[] heights)
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = heights.Length };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in heights)
                layout.RowStyles.Add(new RowStyle(height < 0 ? SizeType.Percent : height == 0 ? SizeType.AutoSize : SizeType.Absolute,
                    height < 0 ? 100 : height));
            return layout;
        }

        private static ListView Grid(params string[] names)
        {
            var list = new ListView { Dock = DockStyle.Fill, View = View.Details, MultiSelect = false,
                FullRowSelect = true, HideSelection = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
                ShowItemToolTips = true };
            Theme.StyleList(list);
            foreach (string name in names) list.Columns.Add(name);
            Action fit = () =>
            {
                var widths = names[0] == "Tên mẫu" ? new[] { .59, .21, .20 } : new[] { .30, .52, .18 };
                int width = Math.Max(0, list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 6);
                for (int i = 0; i < widths.Length; i++) list.Columns[i].Width = (int)(width * widths[i]);
            };
            list.ClientSizeChanged += (sender, args) => fit();
            list.VisibleChanged += (sender, args) =>
            {
                if (list.Visible && list.IsHandleCreated) list.BeginInvoke(fit);
            };
            return list;
        }
    }

    internal sealed class FieldsDialog : Form
    {
        private readonly TextBox[] inputs;
        public string Value(int index) { return inputs[index].Text; }

        public FieldsDialog(string title, string submit, string[] labels, string[] values, int multiline)
        {
            Text = title;
            BackColor = Theme.Page;
            ForeColor = Theme.Ink;
            Font = new Font("Segoe UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ClientSize = new Size(590, Math.Min(550, 70 + labels.Length * 57 + (multiline >= 0 ? 125 : 0)));
            var fields = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            var body = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(12) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.Controls.Add(body);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(8) };
            var ok = MainWindow.ButtonFor(submit, true);
            var cancel = MainWindow.ButtonFor("Hủy");
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange(new Control[] { ok, cancel });
            Controls.Add(fields);
            Controls.Add(actions);
            AcceptButton = ok;
            CancelButton = cancel;
            inputs = new TextBox[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                var label = new Label { Text = labels[i], AutoSize = true, Margin = new Padding(3, 5, 3, 1) };
                var input = new TextBox { Text = values[i] ?? "", AccessibleName = labels[i],
                    Anchor = AnchorStyles.Left | AnchorStyles.Right, Multiline = i == multiline };
                Theme.StyleInput(input);
                if (i == multiline)
                {
                    input.Height = 149;
                    input.ScrollBars = ScrollBars.Vertical;
                }
                inputs[i] = input;
                body.Controls.Add(label);
                body.Controls.Add(input);
            }
            ActiveControl = inputs[0];
        }
    }
}
