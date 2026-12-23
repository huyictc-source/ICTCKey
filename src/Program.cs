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

            if (args.Length >= 2 && args[0] == "--shot-tray")
            {
                using (var core = new Core(true))
                {
                    if (args.Length > 2) Theme.SetMode(2);
                    using (var flyout = new TrayFlyout(core, (p, s) => { }, () => { }, () => { }, () => { }, () => { }, () => { }))
                    {
                        flyout.SuppressAutoHide();
                        flyout.Location = new Point(120, 120);
                        flyout.Shown += (sender, e) => flyout.BeginInvoke(new Action(() =>
                        {
                            using (var bitmap = new Bitmap(flyout.Width, flyout.Height))
                            {
                                flyout.DrawToBitmap(bitmap, new Rectangle(0, 0, flyout.Width, flyout.Height));
                                bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                            }
                            flyout.Close();
                        }));
                        Application.Run(flyout);
                    }
                }
                return;
            }

            using (var identity = WindowsIdentity.GetCurrent())
            using (var instance = new Mutex(false, @"Local\ICTCKey." + identity.User.Value))
            {
                bool acquired;
                int waitMs = args.Contains("--relaunch") ? 3500 : 0;
                try { acquired = instance.WaitOne(waitMs); }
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
        private TrayFlyout flyout;
        private UpdatePopup updatePopup;
        private Panel updateBanner;
        private Label updateBannerLbl;
        private FlatButton updateActionBtn;
        private ProgressBar updateProgress;
        private string downloadedInstallerPath;
        private bool downloadingUpdate;
        private System.Windows.Forms.Timer updateTimer;
        private bool allowShow = true, quitting, syncing;
        private static Icon vietIcon, englishIcon, offIcon;
        private static Icon vietDotIcon, englishDotIcon, offDotIcon;
        private FlatTabBar tabBar;
        private readonly Control[] pages = new Control[6];
        private Panel pageHost;
        private Control[] ictcSubPages;
        private Segmented ictcSwitch;
        private FlatRadio modeViet, modeEn, modeOff;
        private FlatButton themeBtn;
        private readonly TextBox search = new TextBox();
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
            bool isAdmin = false;
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    isAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception) { }
            Version ver = Assembly.GetExecutingAssembly().GetName().Version;
            Text = "ICTC Key · " + ver.Major + "." + ver.Minor + "." + ver.Build + (isAdmin ? " · Admin" : "");
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(680, 585);
            MinimumSize = new Size(630, 540);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            Theme.Track(this, Role.Page);
            Theme.Changed += (sender, args) =>
            {
                Theme.StyleTitleBar(this);
                UpdateThemeButton();
                Invalidate(true);
            };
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
                MinimumSize = new Size(Math.Min(ScalePixels(630), work.Width), Math.Min(ScalePixels(540), work.Height));
                Size = new Size(Math.Min(ScalePixels(690), work.Width), Math.Min(ScalePixels(598), work.Height));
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
                if (ictcSwitch != null) ictcSwitch.SelectedIndex = 0;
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
            if (disposing && updateTimer != null) { updateTimer.Dispose(); updateTimer = null; }
            if (disposing && updatePopup != null) { updatePopup.Dispose(); updatePopup = null; }
            if (disposing && flyout != null) { flyout.Dispose(); flyout = null; }
            if (disposing && tray != null) { tray.Visible = false; tray.Dispose(); tray = null; }
            if (disposing) core.Dispose();
            base.Dispose(disposing);
        }

        // Icon khay hệ thống phẳng, vẽ bằng đường nét vector sắc nét (có thể kèm chấm báo cập nhật).
        private static Icon DrawTrayIcon(Color fill, string mode, bool updateBadge = false)
        {
            int size = Math.Max(32, SystemInformation.SmallIconSize.Width);
            using (var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.ScaleTransform(size / 32f, size / 32f);

                    // Nền squircle phẳng hoàn toàn.
                    using (var path = Theme.Round(new Rectangle(1, 1, 30, 30), 8))
                    using (var brush = new SolidBrush(fill))
                        g.FillPath(brush, path);

                    using (var pen = new Pen(Color.White, 3.2f)
                    {
                        StartCap = System.Drawing.Drawing2D.LineCap.Round,
                        EndCap = System.Drawing.Drawing2D.LineCap.Round,
                        LineJoin = System.Drawing.Drawing2D.LineJoin.Round
                    })
                    {
                        if (mode == "E")
                        {
                            // Chữ E hình học phẳng, tối giản.
                            g.DrawLine(pen, 11.2f, 9.2f, 11.2f, 22.8f);
                            g.DrawLine(pen, 11.2f, 9.2f, 21.2f, 9.2f);
                            g.DrawLine(pen, 11.2f, 16.0f, 19.6f, 16.0f);
                            g.DrawLine(pen, 11.2f, 22.8f, 21.2f, 22.8f);
                        }
                        else
                        {
                            // Chữ V hình học phẳng.
                            g.DrawLines(pen, new[]
                            {
                                new PointF(9.6f, 9.6f),
                                new PointF(16.0f, 22.8f),
                                new PointF(22.4f, 9.6f)
                            });
                            if (mode == "V")
                            {
                                // Chấm nhấn vàng đồng bộ với icon chính.
                                using (var dot = new SolidBrush(Color.FromArgb(255, 196, 36)))
                                    g.FillEllipse(dot, 22.8f, 5.2f, 4.4f, 4.4f);
                            }
                            else
                            {
                                // Gạch chéo báo đang tắt bộ gõ.
                                using (var slash = new Pen(Color.FromArgb(235, 255, 255, 255), 2.4f)
                                {
                                    StartCap = System.Drawing.Drawing2D.LineCap.Round,
                                    EndCap = System.Drawing.Drawing2D.LineCap.Round
                                })
                                    g.DrawLine(slash, 7.2f, 24.8f, 24.8f, 7.2f);
                            }
                        }
                    }
                    if (updateBadge)
                    {
                        // Chấm đỏ nhỏ góc dưới phải báo có phiên bản mới.
                        using (var ring = new SolidBrush(Color.White))
                            g.FillEllipse(ring, 19.5f, 19.5f, 11.5f, 11.5f);
                        using (var badge = new SolidBrush(Color.FromArgb(239, 68, 68)))
                            g.FillEllipse(badge, 21.0f, 21.0f, 8.5f, 8.5f);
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
                vietIcon = DrawTrayIcon(Color.FromArgb(0, 103, 192), "V", false);
                englishIcon = DrawTrayIcon(Color.FromArgb(217, 119, 6), "E", false);
                offIcon = DrawTrayIcon(Color.FromArgb(122, 130, 145), "Off", false);
                vietDotIcon = DrawTrayIcon(Color.FromArgb(0, 103, 192), "V", true);
                englishDotIcon = DrawTrayIcon(Color.FromArgb(217, 119, 6), "E", true);
                offDotIcon = DrawTrayIcon(Color.FromArgb(122, 130, 145), "Off", true);
            }
            flyout = new TrayFlyout(core,
                (page, sub) =>
                {
                    ShowWindow();
                    ShowPage(page);
                    if (page == 5 && ictcSwitch != null && sub >= 0 && sub < 3) ictcSwitch.SelectedIndex = sub;
                },
                () => { using (var d = new MacroDialog(core)) d.ShowDialog(Visible ? (IWin32Window)this : null); },
                () => { using (var d = new TestDialog()) d.ShowDialog(Visible ? (IWin32Window)this : null); },
                RestartEngine,
                RunAsAdmin,
                () => { quitting = true; if (tray != null) tray.Visible = false; Close(); },
                async () =>
                {
                    try
                    {
                        var info = (core.AvailableUpdate != null && core.AvailableUpdate.IsNewer)
                            ? core.AvailableUpdate
                            : await core.CheckUpdateAsync(false);
                        await HandleUpdateResultAsync(info);
                    }
                    catch (Exception error) { ShowError(error); }
                });

            tray = new NotifyIcon { Visible = true, Icon = vietIcon, Text = "ICTC Key" };
            tray.MouseUp += (sender, args) =>
            {
                if (args.Button == MouseButtons.Right)
                {
                    if (flyout.Visible) flyout.Hide();
                    else flyout.ShowAtCursor();
                }
                else if (args.Button == MouseButtons.Left && core.Hook.Running) core.Hook.Toggle();
            };
            tray.DoubleClick += (sender, args) => { if (flyout.Visible) flyout.Hide(); ShowWindow(); };
            tray.BalloonTipClicked += (sender, args) =>
            {
                if (core.AvailableUpdate != null && core.AvailableUpdate.IsNewer)
                    ShowUpdatePopup(core.AvailableUpdate);
            };
            core.StateChanged += (sender, args) => RefreshTray();
            core.Hook.ConvertRequested += (sender, args) =>
                tray.ShowBalloonTip(1500, "ICTC Key", ConvertTab.ConvertClipboard(core) ? "Đã chuyển mã nội dung clipboard." : "Clipboard không có văn bản.", ToolTipIcon.Info);
            RefreshTray();
            var rivals = Diagnostics.FindRunningRivals();
            if (rivals.Count > 0)
                tray.ShowBalloonTip(4000, "ICTC Key · Cảnh báo xung đột",
                    "Phát hiện bộ gõ khác đang chạy: " + String.Join(", ", rivals) + ". Nên thoát để tránh lỗi gõ.", ToolTipIcon.Warning);

            core.UpdateFound += (sender, args) =>
            {
                RefreshTray();
                ShowUpdateBanner();
                ShowUpdatePopup(core.AvailableUpdate);
            };
            StartBackgroundUpdateCheck();
            // Kiểm tra định kỳ mỗi 6 giờ khi chạy nền lâu ngày.
            updateTimer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 };
            updateTimer.Tick += async (sender, args) =>
            {
                if (core.Settings.AutoCheckUpdate && !IsDisposed) await core.CheckUpdateAsync(true);
            };
            updateTimer.Start();
        }

        private async void StartBackgroundUpdateCheck()
        {
            if (!core.Settings.AutoCheckUpdate) return;
            await System.Threading.Tasks.Task.Delay(3500);
            if (!IsDisposed) await core.CheckUpdateAsync(true);
        }

        private void ShowUpdateBanner()
        {
            if (updateBanner == null || core.AvailableUpdate == null || !core.AvailableUpdate.IsNewer) return;
            updateBannerLbl.Text = "Đã có phiên bản mới " + core.AvailableUpdate.Tag + " (hiện tại " + Updater.CurrentVersionText + ")";
            updateActionBtn.Text = downloadedInstallerPath != null
                ? "Khởi động lại & Cài " + core.AvailableUpdate.Tag
                : "Tải cập nhật";
            updateBanner.Visible = true;
        }

        private void ShowUpdatePopup(ReleaseInfo info)
        {
            if (info == null || !info.IsNewer || IsDisposed) return;
            if (updatePopup == null || updatePopup.IsDisposed)
                updatePopup = new UpdatePopup(path =>
                {
                    downloadedInstallerPath = path;
                    InstallDownloadedUpdate();
                });
            updatePopup.ShowRelease(info, downloadedInstallerPath);
        }

        internal System.Threading.Tasks.Task HandleUpdateResultAsync(ReleaseInfo info)
        {
            if (info == null) return System.Threading.Tasks.Task.CompletedTask;
            if (!info.IsNewer)
            {
                MessageBox.Show(Visible ? (IWin32Window)this : null,
                    "Bạn đang dùng phiên bản mới nhất (ICTC Key " + Updater.CurrentVersionText + ").",
                    "ICTC Key · Cập nhật", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return System.Threading.Tasks.Task.CompletedTask;
            }
            core.AvailableUpdate = info;
            ShowUpdateBanner();
            ShowUpdatePopup(info);
            return System.Threading.Tasks.Task.CompletedTask;
        }

        private async System.Threading.Tasks.Task StartDownloadUpdateAsync()
        {
            if (downloadingUpdate || core.AvailableUpdate == null) return;
            var info = core.AvailableUpdate;
            if (String.IsNullOrEmpty(info.InstallerUrl))
            {
                updateBannerLbl.Text = "Manifest cập nhật chưa có tệp cài đặt (.exe).";
                return;
            }
            downloadingUpdate = true;
            updateActionBtn.Enabled = false;
            updateProgress.Value = 0;
            updateProgress.Visible = true;
            updateBannerLbl.Text = "Đang tải " + info.Tag + "… 0%";
            try
            {
                string path = await Updater.DownloadAndVerifyAsync(info, pct =>
                {
                    if (!IsDisposed)
                        BeginInvoke(new Action(() =>
                        {
                            updateProgress.Value = Math.Max(0, Math.Min(100, pct));
                            updateBannerLbl.Text = pct < 100
                                ? "Đang tải " + info.Tag + "… " + pct + "%"
                                : "Đang xác thực SHA-512…";
                        }));
                });
                if (IsDisposed) return;
                downloadedInstallerPath = path;
                updateProgress.Visible = false;
                updateBannerLbl.Text = "✓ Đã xác thực SHA-512 cho " + info.Tag + " — sẵn sàng cài đặt";
                updateActionBtn.Text = "Khởi động lại & Cài " + info.Tag;
                updateActionBtn.Width = ScalePixels(190);
                updateActionBtn.Enabled = true;
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                {
                    updateProgress.Visible = false;
                    updateBannerLbl.Text = "Lỗi tải cập nhật: " + error.Message;
                    updateActionBtn.Text = "Thử lại";
                    updateActionBtn.Enabled = true;
                }
            }
            finally { downloadingUpdate = false; }
        }

        private void InstallDownloadedUpdate()
        {
            if (String.IsNullOrEmpty(downloadedInstallerPath) || !File.Exists(downloadedInstallerPath)) return;
            try
            {
                Updater.LaunchSilentUpgrade(downloadedInstallerPath);
                quitting = true;
                if (tray != null) tray.Visible = false;
                Close();
            }
            catch (Exception error) { ShowError(error); }
        }

        private void RestartEngine()
        {
            try
            {
                core.SetPower(false);
                core.SetPower(true);
            }
            catch (Exception error) { ShowError(error); }
        }

        private void RunAsAdmin()
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                Process.Start(new ProcessStartInfo(exe, "--relaunch --tray")
                {
                    UseShellExecute = true,
                    Verb = "runas"
                });
                quitting = true;
                if (tray != null) tray.Visible = false;
                Close();
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (Exception error) { ShowError(error); }
        }

        private void RefreshTray()
        {
            if (tray == null) return;
            bool running = core.Hook.Running, viet = core.Hook.Vietnamese;
            bool hasUpdate = core.AvailableUpdate != null && core.AvailableUpdate.IsNewer;
            tray.Icon = !running ? (hasUpdate ? offDotIcon : offIcon) :
                viet ? (hasUpdate ? vietDotIcon : vietIcon) : (hasUpdate ? englishDotIcon : englishIcon);
            tray.Text = "ICTC Key · " + (!running ? "đang tắt" : viet ? "Tiếng Việt" : "Tiếng Anh") +
                (hasUpdate ? " · Có bản mới " + core.AvailableUpdate.Tag : "");
        }

        private void ShowWindow()
        {
            allowShow = true;
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        private void UpdateThemeButton()
        {
            if (themeBtn == null) return;
            themeBtn.Text = Theme.Dark ? "Sáng" : "Tối";
            themeBtn.Invalidate();
        }

        private Control BuildControlCard()
        {
            var binder = new Binder(core);
            var card = new FlatCard
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(ScalePixels(16), ScalePixels(12), ScalePixels(16), ScalePixels(12)),
                Margin = Padding.Empty
            };

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Margin = Padding.Empty
            };
            Theme.Track(grid, Role.Surface);
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ScalePixels(86)));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(24)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(35)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(35)));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(34)));

            var title = new Label
            {
                Text = "Điều khiển", AutoSize = false, Dock = DockStyle.Fill,
                Font = Theme.Font(10f, FontStyle.Bold), TextAlign = ContentAlignment.TopLeft
            };
            Theme.Track(title, Role.Ink);
            grid.Controls.Add(title, 0, 0);
            grid.SetColumnSpan(title, 2);

            var lblEnc = new Label { Text = "Bảng mã", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            var lblMet = new Label { Text = "Kiểu gõ", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            var lblMode = new Label { Text = "Chế độ", AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            Theme.Track(lblEnc, Role.Ink);
            Theme.Track(lblMet, Role.Ink);
            Theme.Track(lblMode, Role.Ink);

            var encoding = binder.Combo(new[] { "Unicode dựng sẵn", "Unicode tổ hợp" },
                () => core.Settings.Decomposed ? 1 : 0, i => core.Settings.Decomposed = i == 1);
            encoding.Dock = DockStyle.Fill;
            encoding.Margin = new Padding(0, ScalePixels(3), 0, ScalePixels(3));

            var methodRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            Theme.Track(methodRow, Role.Surface);
            methodRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            methodRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ScalePixels(40)));
            methodRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var method = binder.Combo(new[] { "Telex", "VNI", "Telex đơn giản", "VIQR" },
                () => core.Settings.Method, i => core.Settings.Method = i);
            method.Dock = DockStyle.Fill;
            method.Margin = new Padding(0, ScalePixels(3), ScalePixels(6), ScalePixels(3));
            var testIcon = new FlatButton("", false, "\uE70F")
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, ScalePixels(2), 0, ScalePixels(2)),
                AccessibleName = "Gõ thử"
            };
            var tip = new ToolTip();
            tip.SetToolTip(testIcon, "Mở hộp thoại gõ thử");
            testIcon.Click += (sender, args) => { using (var d = new TestDialog()) d.ShowDialog(this); };
            methodRow.Controls.Add(method, 0, 0);
            methodRow.Controls.Add(testIcon, 1, 0);

            var modes = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(modes, Role.Surface);
            modeViet = new FlatRadio("Tiếng Việt") { FitText = true, Margin = new Padding(0, ScalePixels(3), ScalePixels(14), 0) };
            modeEn = new FlatRadio("Tiếng Anh") { FitText = true, Margin = new Padding(0, ScalePixels(3), ScalePixels(14), 0) };
            modeOff = new FlatRadio("Tắt bộ gõ") { FitText = true, Margin = new Padding(0, ScalePixels(3), 0, 0) };
            modeViet.Size = modeViet.GetPreferredSize(Size.Empty);
            modeEn.Size = modeEn.GetPreferredSize(Size.Empty);
            modeOff.Size = modeOff.GetPreferredSize(Size.Empty);
            modeViet.CheckedChanged += (sender, args) =>
            {
                if (syncing || !modeViet.Checked) return;
                if (!core.Running) core.SetPower(true);
                core.Hook.SetVietnamese(true);
            };
            modeEn.CheckedChanged += (sender, args) =>
            {
                if (syncing || !modeEn.Checked) return;
                if (!core.Running) core.SetPower(true);
                core.Hook.SetVietnamese(false);
            };
            modeOff.CheckedChanged += (sender, args) =>
            {
                if (syncing || !modeOff.Checked) return;
                if (core.Running) core.SetPower(false);
            };
            modes.Controls.AddRange(new Control[] { modeViet, modeEn, modeOff });

            grid.Controls.Add(lblEnc, 0, 1);
            grid.Controls.Add(encoding, 1, 1);
            grid.Controls.Add(lblMet, 0, 2);
            grid.Controls.Add(methodRow, 1, 2);
            grid.Controls.Add(lblMode, 0, 3);
            grid.Controls.Add(modes, 1, 3);
            card.Controls.Add(grid);

            core.StateChanged += (sender, args) => SyncTopBar();
            SyncTopBar();
            return card;
        }

        private void SyncTopBar()
        {
            if (modeViet == null) return;
            syncing = true;
            if (!core.Running) modeOff.Checked = true;
            else if (core.Hook.Vietnamese) modeViet.Checked = true;
            else modeEn.Checked = true;
            syncing = false;
        }

        private void BuildShell()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
                Padding = new Padding(ScalePixels(16), ScalePixels(14), ScalePixels(16), ScalePixels(12)),
                Margin = Padding.Empty
            };
            Theme.Track(root, Role.Page);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(156)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(44)));
            Controls.Add(root);

            // Thanh thông báo bản mới (ẩn khi đã mới nhất; hiện khi phát hiện bản mới + thanh tiến trình % + SHA-512).
            updateBanner = new Panel
            {
                Dock = DockStyle.Top, Height = ScalePixels(44), Visible = false,
                Padding = new Padding(ScalePixels(12), ScalePixels(5), ScalePixels(8), ScalePixels(5)),
                Margin = new Padding(0, 0, 0, ScalePixels(8))
            };
            updateBanner.BackColor = Theme.AccentTint;
            Theme.Changed += (sender, args) => updateBanner.BackColor = Theme.AccentTint;
            updateBannerLbl = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.Font(9f, FontStyle.Bold), BackColor = Color.Transparent
            };
            Theme.Track(updateBannerLbl, Role.Ink);
            updateProgress = new ProgressBar
            {
                Dock = DockStyle.Bottom, Height = ScalePixels(4), Minimum = 0, Maximum = 100, Visible = false
            };
            updateActionBtn = new FlatButton("Tải cập nhật", true, "\uE896")
            {
                Dock = DockStyle.Right, Width = ScalePixels(142), Margin = Padding.Empty
            };
            updateActionBtn.Click += async (sender, args) =>
            {
                if (downloadedInstallerPath != null && File.Exists(downloadedInstallerPath))
                    InstallDownloadedUpdate();
                else
                    await StartDownloadUpdateAsync();
            };
            updateBanner.Controls.Add(updateBannerLbl);
            updateBanner.Controls.Add(updateActionBtn);
            updateBanner.Controls.Add(updateProgress);
            root.Controls.Add(updateBanner, 0, 0);

            // Hàng trên cùng: Thẻ Điều khiển (trái) + Nút Đóng / Thoát / Chủ đề (phải).
            var topRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, ScalePixels(10)) };
            Theme.Track(topRow, Role.Page);
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ScalePixels(126)));
            topRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            topRow.Controls.Add(BuildControlCard(), 0, 0);

            var actions = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(ScalePixels(12), 0, 0, 0), Margin = Padding.Empty };
            Theme.Track(actions, Role.Page);
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(36)));
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(36)));
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(36)));
            actions.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(36)));

            var closeBtn = new FlatButton("Đóng", true, "\uE73E") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, ScalePixels(4)) };
            var quitBtn = new FlatButton("Thoát", false, "\uE711") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, ScalePixels(4)) };
            var checkUpdBtn = new FlatButton("Cập nhật", false, "\uE896") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, ScalePixels(4)) };
            themeBtn = new FlatButton(Theme.Dark ? "Sáng" : "Tối", false, "\uE708") { Dock = DockStyle.Fill, Margin = Padding.Empty };
            closeBtn.Click += (sender, args) => Close();
            quitBtn.Click += (sender, args) => { quitting = true; if (tray != null) tray.Visible = false; Close(); };
            checkUpdBtn.Click += async (sender, args) =>
            {
                checkUpdBtn.Enabled = false;
                checkUpdBtn.Text = "Đang tìm…";
                try
                {
                    var info = await core.CheckUpdateAsync(false);
                    await HandleUpdateResultAsync(info);
                }
                catch (Exception error) { ShowError(error); }
                finally
                {
                    if (!IsDisposed) { checkUpdBtn.Text = "Cập nhật"; checkUpdBtn.Enabled = true; }
                }
            };
            themeBtn.Click += (sender, args) =>
            {
                core.Settings.ThemeMode = Theme.Dark ? 1 : 2;
                core.Save();
                Theme.SetMode(core.Settings.ThemeMode);
            };
            actions.Controls.Add(closeBtn, 0, 0);
            actions.Controls.Add(quitBtn, 0, 1);
            actions.Controls.Add(checkUpdBtn, 0, 2);
            actions.Controls.Add(themeBtn, 0, 3);
            topRow.Controls.Add(actions, 1, 0);
            root.Controls.Add(topRow, 0, 1);

            // Phần giữa: Thanh thẻ ngang + Thẻ nội dung bo góc.
            var mid = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            Theme.Track(mid, Role.Page);
            tabBar = new FlatTabBar(
                new[] { "\uE765", "\uE734", "\uE945", "\uE713", "\uE8AB", "\uE8A5" },
                new[] { "Cơ bản", "Trợ lý AI", "Phím tắt", "Hệ thống", "Chuyển mã", "ICTC" })
            {
                Dock = DockStyle.Top
            };
            var cardHost = new FlatCard
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(2, 2, 2, 2)
            };
            pageHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            Theme.Track(pageHost, Role.Surface);
            cardHost.Controls.Add(pageHost);
            mid.Controls.Add(cardHost);
            mid.Controls.Add(tabBar);
            root.Controls.Add(mid, 0, 2);

            pages[0] = new BasicTab(core);
            pages[1] = new AiTab(core);
            pages[2] = new HotkeyTab(core);
            pages[3] = new SystemTab(core);
            pages[4] = new ConvertTab(core);
            for (int i = 0; i < 5; i++) pageHost.Controls.Add(pages[i]);
            tabBar.SelectedChanged += (sender, args) => SelectPage(tabBar.SelectedIndex);

            // Chân cửa sổ: Thiết lập mặc định + Gõ thử (trái) và nhãn ICTC Key (phải).
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(0, ScalePixels(10), 0, 0), Margin = Padding.Empty };
            Theme.Track(footer, Role.Page);
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var footerLeft = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            Theme.Track(footerLeft, Role.Page);
            var resetBtn = new FlatButton("Thiết lập mặc định", false, "\uE72C");
            resetBtn.Click += (sender, args) =>
            {
                if (Confirm("Đưa mọi tuỳ chọn bộ gõ về mặc định? Danh sách gõ tắt vẫn được giữ lại."))
                    core.Replace(new InputSettings(), true);
            };
            var testBtn = new FlatButton("Gõ thử", false, "\uE765");
            testBtn.Click += (sender, args) => { using (var d = new TestDialog()) d.ShowDialog(this); };
            footerLeft.Controls.Add(resetBtn);
            footerLeft.Controls.Add(testBtn);
            footer.Controls.Add(footerLeft, 0, 0);

            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            var brand = new Label
            {
                Text = "ICTC Key " + v.Major + "." + v.Minor,
                AutoSize = true, Cursor = Cursors.Hand,
                Font = Theme.Font(9.5f, FontStyle.Regular),
                Margin = new Padding(8, ScalePixels(8), 2, 0)
            };
            brand.ForeColor = Theme.Accent;
            Theme.Changed += (sender, args) => brand.ForeColor = Theme.Accent;
            brand.Click += (sender, args) =>
            {
                MessageBox.Show(this,
                    "ICTC Key " + v.Major + "." + v.Minor + "." + v.Build + "\nBộ gõ tiếng Việt tích hợp, mẫu văn bản và rà soát.\n\nThư mục dữ liệu:\n" +
                    Path.GetDirectoryName(InputSettings.FilePath),
                    "ICTC Key", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            footer.Controls.Add(brand, 1, 0);
            root.Controls.Add(footer, 0, 3);

            SelectPage(0);
        }

        private Control BuildIctcTab()
        {
            var container = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
                Padding = new Padding(ScalePixels(12), ScalePixels(10), ScalePixels(12), ScalePixels(8)),
                Margin = Padding.Empty
            };
            Theme.Track(container, Role.Surface);
            container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            container.RowStyles.Add(new RowStyle(SizeType.Absolute, ScalePixels(40)));
            container.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            container.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            ictcSwitch = new Segmented("Mẫu văn bản", "Rà soát", "Hệ sinh thái") { SelectedIndex = 0, Width = ScalePixels(340), Anchor = AnchorStyles.Left };
            var innerHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, ScalePixels(4), 0, 0) };
            Theme.Track(innerHost, Role.Surface);
            ictcSubPages = new Control[] { BuildSnippets(), new ReviewPanel(), BuildIntegration() };
            foreach (Control sub in ictcSubPages) innerHost.Controls.Add(sub);

            Action<int> pick = idx =>
            {
                for (int i = 0; i < ictcSubPages.Length; i++) ictcSubPages[i].Visible = i == idx;
                status.Visible = idx == 0 || idx == 2;
                ictcSubPages[idx].BringToFront();
            };
            ictcSwitch.SelectedChanged += (sender, args) => pick(ictcSwitch.SelectedIndex);
            Theme.Track(status, Role.Muted);
            status.AutoSize = false;
            status.Dock = DockStyle.Fill;
            status.MinimumSize = new Size(0, TextRenderer.MeasureText("Ag", Font).Height + 3);
            status.Margin = new Padding(2, 6, 0, 0);

            container.Controls.Add(ictcSwitch, 0, 0);
            container.Controls.Add(innerHost, 0, 1);
            container.Controls.Add(status, 0, 2);
            pick(0);
            return container;
        }

        internal void ShowPage(int index)
        {
            int clamped = Math.Max(0, Math.Min(pages.Length - 1, index));
            tabBar.SelectedIndex = clamped;
            SelectPage(clamped);
        }

        private void EnsurePage(int index)
        {
            if (pages[index] != null) return;
            if (index == 5)
            {
                pages[5] = BuildIctcTab();
                pages[5].Visible = false;
                if (pageHost != null) pageHost.Controls.Add(pages[5]);
            }
        }

        private void SelectPage(int index)
        {
            EnsurePage(index);
            for (int i = 0; i < pages.Length; i++)
                if (pages[i] != null) pages[i].Visible = i == index;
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
