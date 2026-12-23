using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ICTCKey
{
    // Popup thông báo & cài đặt cập nhật nhỏ gọn ở góc dưới bên phải màn hình (không cần mở trình duyệt GitHub).
    internal sealed class UpdatePopup : Form
    {
        private readonly Action<string> installAction;
        private ReleaseInfo release;
        private string downloadedPath;
        private bool downloading;

        private Label titleLbl;
        private Label versionBadge;
        private Label detailLbl;
        private Label statusLbl;
        private FlatProgressBar progressBar;
        private FlatButton primaryBtn;
        private FlatButton laterBtn;
        private FlatButton closeBtn;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                cp.ExStyle |= 0x00000080;    // WS_EX_TOOLWINDOW (không hiện trên Taskbar / Alt+Tab)
                return cp;
            }
        }

        public UpdatePopup(Action<string> installAction)
        {
            this.installAction = installAction;

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Font(9f);
            KeyPreview = true;

            ClientSize = new Size(Theme.Px(348), Theme.Px(168));
            Theme.Track(this, Role.Surface);

            BuildLayout();

            HandleCreated += (sender, args) => ApplyWin11Frame();
            Theme.Changed += (sender, args) =>
            {
                ApplyWin11Frame();
                StyleBadge();
                Invalidate(true);
            };
            KeyDown += (sender, args) =>
            {
                if (args.KeyCode == Keys.Escape && !downloading) Hide();
            };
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

        private void StyleBadge()
        {
            if (versionBadge == null) return;
            versionBadge.BackColor = Theme.AccentTint;
            versionBadge.ForeColor = Theme.Accent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Line, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            // Đường nhấn Accent mảnh phía trên tạo nhận diện hiện đại.
            using (var accent = new SolidBrush(Theme.Accent))
                e.Graphics.FillRectangle(accent, 0, 0, Width, Theme.Px(3));
        }

        private void BuildLayout()
        {
            int pad = Theme.Px(14);
            int w = ClientSize.Width - pad * 2;
            int y = Theme.Px(14);

            var logo = new PictureBox
            {
                Size = new Size(Theme.Px(22), Theme.Px(22)),
                Location = new Point(pad, y),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            try
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ICTCKey.Icon"))
                using (var ico = new Icon(stream, 32, 32))
                    logo.Image = ico.ToBitmap();
            }
            catch (Exception) { }
            Controls.Add(logo);

            titleLbl = new Label
            {
                Text = "Cập nhật ICTC Key",
                Location = new Point(pad + Theme.Px(28), y + Theme.Px(1)),
                AutoSize = true,
                Font = Theme.Font(9.8f, FontStyle.Bold),
                BackColor = Color.Transparent
            };
            Theme.Track(titleLbl, Role.Ink);
            Controls.Add(titleLbl);

            versionBadge = new Label
            {
                Text = "v1.0.0",
                AutoSize = true,
                Font = Theme.Font(8.2f, FontStyle.Bold),
                Padding = new Padding(Theme.Px(6), Theme.Px(2), Theme.Px(6), Theme.Px(2)),
                Location = new Point(pad + Theme.Px(168), y + Theme.Px(1))
            };
            StyleBadge();
            Controls.Add(versionBadge);

            closeBtn = new FlatButton("", false, "\uE711")
            {
                Size = new Size(Theme.Px(26), Theme.Px(26)),
                Location = new Point(ClientSize.Width - pad - Theme.Px(26), y - Theme.Px(2)),
                AccessibleName = "Đóng"
            };
            closeBtn.Click += (sender, args) => { if (!downloading) Hide(); };
            Controls.Add(closeBtn);

            y += Theme.Px(30);

            detailLbl = new Label
            {
                Location = new Point(pad, y),
                Size = new Size(w, Theme.Px(38)),
                Font = Theme.Font(8.8f),
                AutoEllipsis = true,
                BackColor = Color.Transparent
            };
            Theme.Track(detailLbl, Role.Muted);
            Controls.Add(detailLbl);

            y += Theme.Px(42);

            statusLbl = new Label
            {
                Location = new Point(pad, y),
                Size = new Size(w, Theme.Px(18)),
                Font = Theme.Font(8.3f, FontStyle.Bold),
                AutoEllipsis = true,
                Visible = false,
                BackColor = Color.Transparent
            };
            Theme.Track(statusLbl, Role.Ink);
            Controls.Add(statusLbl);

            progressBar = new FlatProgressBar
            {
                Location = new Point(pad, y + Theme.Px(20)),
                Size = new Size(w, Theme.Px(6)),
                Visible = false
            };
            Controls.Add(progressBar);

            int btnY = ClientSize.Height - pad - Theme.Px(34);
            int laterW = Theme.Px(82);
            int gap = Theme.Px(8);
            int primaryW = w - laterW - gap;

            primaryBtn = new FlatButton("Cập nhật & Cài đặt", true, "\uE896")
            {
                Location = new Point(pad, btnY),
                Size = new Size(primaryW, Theme.Px(34))
            };
            primaryBtn.Click += async (sender, args) => await RunUpdateAndInstallAsync();
            Controls.Add(primaryBtn);

            laterBtn = new FlatButton("Để sau", false)
            {
                Location = new Point(pad + primaryW + gap, btnY),
                Size = new Size(laterW, Theme.Px(34))
            };
            laterBtn.Click += (sender, args) => { if (!downloading) Hide(); };
            Controls.Add(laterBtn);
        }

        public void ShowRelease(ReleaseInfo info, string existingInstallerPath = null)
        {
            if (info == null || !info.IsNewer) return;
            release = info;
            if (!String.IsNullOrEmpty(existingInstallerPath) && File.Exists(existingInstallerPath))
                downloadedPath = existingInstallerPath;

            versionBadge.Text = info.Tag;
            versionBadge.Location = new Point(titleLbl.Right + Theme.Px(8), titleLbl.Top + Theme.Px(1));

            string sizeText = info.Size > 0
                ? String.Format(" ({0:0.0} MB)", info.Size / (1024.0 * 1024.0))
                : "";
            string notes = CleanNotes(info.Notes);
            string summary = "Phiên bản " + Updater.CurrentVersionText + " → " + info.VersionText + sizeText;
            detailLbl.Text = String.IsNullOrEmpty(notes) ? summary + "\nBấm cập nhật để tải và cài đặt tự động ngay." : summary + "\n" + notes;

            if (!downloading)
            {
                if (!String.IsNullOrEmpty(downloadedPath) && File.Exists(downloadedPath))
                {
                    statusLbl.Text = "✓ Đã tải và xác thực SHA-512 — sẵn sàng cài đặt";
                    statusLbl.Visible = true;
                    progressBar.Visible = false;
                    primaryBtn.Text = "Cài đặt " + info.Tag + " ngay";
                    primaryBtn.Enabled = true;
                }
                else
                {
                    statusLbl.Visible = false;
                    progressBar.Visible = false;
                    progressBar.Value = 0;
                    primaryBtn.Text = "Cập nhật & Cài đặt";
                    primaryBtn.Enabled = true;
                }
                laterBtn.Enabled = true;
                closeBtn.Enabled = true;
            }

            PositionBottomRight();
            if (!Visible) Show();
            BringToFront();
        }

        public void PositionBottomRight()
        {
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            int margin = Theme.Px(16);
            Location = new Point(work.Right - Width - margin, work.Bottom - Height - margin);
        }

        private async Task RunUpdateAndInstallAsync()
        {
            if (downloading || release == null) return;

            if (!String.IsNullOrEmpty(downloadedPath) && File.Exists(downloadedPath))
            {
                LaunchInstall(downloadedPath);
                return;
            }

            if (String.IsNullOrEmpty(release.InstallerUrl))
            {
                statusLbl.Text = "Không tìm thấy tệp cài đặt trong bản phát hành.";
                statusLbl.Visible = true;
                return;
            }

            downloading = true;
            primaryBtn.Enabled = false;
            primaryBtn.Text = "Đang tải…";
            laterBtn.Enabled = false;
            closeBtn.Enabled = false;
            statusLbl.Text = "Đang tải " + release.Tag + "… 0%";
            statusLbl.Visible = true;
            progressBar.Value = 0;
            progressBar.Visible = true;

            try
            {
                string path = await Updater.DownloadAndVerifyAsync(release, pct =>
                {
                    if (!IsDisposed)
                        BeginInvoke(new Action(() =>
                        {
                            progressBar.Value = Math.Max(0, Math.Min(100, pct));
                            statusLbl.Text = pct < 100
                                ? "Đang tải " + release.Tag + "… " + pct + "%"
                                : "Đang xác thực chữ ký SHA-512…";
                        }));
                });
                if (IsDisposed) return;

                downloadedPath = path;
                progressBar.Value = 100;
                statusLbl.Text = "✓ Đã xác thực SHA-512 — đang cài đặt " + release.Tag + "…";
                primaryBtn.Text = "Đang cài đặt…";
                await Task.Delay(350);
                if (!IsDisposed) LaunchInstall(path);
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                {
                    progressBar.Visible = false;
                    statusLbl.Text = "Lỗi: " + error.Message;
                    primaryBtn.Text = "Thử lại";
                    primaryBtn.Enabled = true;
                    laterBtn.Enabled = true;
                    closeBtn.Enabled = true;
                }
            }
            finally
            {
                downloading = false;
            }
        }

        private void LaunchInstall(string path)
        {
            try
            {
                if (installAction != null) installAction(path);
            }
            catch (Exception error)
            {
                statusLbl.Text = "Không thể chạy bộ cài: " + error.Message;
                statusLbl.Visible = true;
                primaryBtn.Text = "Thử lại";
                primaryBtn.Enabled = true;
                laterBtn.Enabled = true;
                closeBtn.Enabled = true;
            }
        }

        private static string CleanNotes(string raw)
        {
            if (String.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Replace("\r", " ").Replace("\n", " ").Trim();
            while (s.Contains("  ")) s = s.Replace("  ", " ");
            return s.Length > 95 ? s.Substring(0, 92) + "…" : s;
        }
    }

    // Thanh tiến trình phẳng bo góc đồng bộ chủ đề sáng/tối.
    internal sealed class FlatProgressBar : Control
    {
        private int val;

        public FlatProgressBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }

        public int Value
        {
            get { return val; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (val == clamped) return;
                val = clamped;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int r = Math.Max(2, Height / 2);
            var full = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var trackPath = Theme.Round(full, r))
            using (var trackBrush = new SolidBrush(Theme.FieldHover))
                g.FillPath(trackBrush, trackPath);

            if (val > 0)
            {
                int fillW = Math.Max(Height, (int)Math.Round((Width - 1) * (val / 100.0)));
                var fillRect = new Rectangle(0, 0, Math.Min(Width - 1, fillW), Height - 1);
                using (var fillPath = Theme.Round(fillRect, r))
                using (var fillBrush = new SolidBrush(Theme.Accent))
                    g.FillPath(fillBrush, fillPath);
            }
        }
    }
}
