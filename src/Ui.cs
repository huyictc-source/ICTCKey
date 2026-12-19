using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ICTCKey
{
    internal enum Role { Page, Surface, Ink, Muted, Input, List, Line }

    // Bảng màu sáng/tối và thành phần giao diện phẳng dùng chung.
    internal static class Theme
    {
        public static Color Ink, Muted, Accent, AccentDark, AccentTint, Page, Surface, Field, Line, Good, Warm, Danger;
        public static bool Dark { get; private set; }
        public static event EventHandler Changed;
        private static readonly List<KeyValuePair<WeakReference, Role>> Tracked = new List<KeyValuePair<WeakReference, Role>>();

        static Theme() { Set(false); }

        public static bool SystemPrefersDark()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return value is int && (int)value == 0;
                }
            }
            catch (Exception) { return false; }
        }

        // mode: 0 theo hệ thống, 1 sáng, 2 tối.
        public static void SetMode(int mode)
        {
            Set(mode == 2 || (mode == 0 && SystemPrefersDark()));
            foreach (var pair in Tracked.ToArray())
            {
                var control = pair.Key.Target as Control;
                if (control != null && !control.IsDisposed) Style(control, pair.Value);
            }
            Tracked.RemoveAll(pair => !pair.Key.IsAlive);
            if (Changed != null) Changed(null, EventArgs.Empty);
        }

        private static void Set(bool dark)
        {
            Dark = dark;
            // Màu chính: xanh dương sắc nét hơn ở chế độ tối
            Accent    = dark ? Color.FromArgb(82, 200, 255)  : Color.FromArgb(0, 108, 200);
            AccentDark= dark ? Color.FromArgb(130, 215, 255) : Color.FromArgb(0,  86, 162);
            AccentTint= dark ? Color.FromArgb(32,  54,  78)  : Color.FromArgb(224, 238, 252);
            Ink       = dark ? Color.FromArgb(240, 241, 245) : Color.FromArgb(18,  22,  32);
            Muted     = dark ? Color.FromArgb(160, 165, 178) : Color.FromArgb(96, 104, 120);
            Page      = dark ? Color.FromArgb(28,  28,  32)  : Color.FromArgb(234, 236, 242);
            Surface   = dark ? Color.FromArgb(40,  40,  46)  : Color.White;
            Field     = dark ? Color.FromArgb(52,  52,  60)  : Color.FromArgb(238, 240, 245);
            Line      = dark ? Color.FromArgb(60,  60,  70)  : Color.FromArgb(220, 224, 232);
            Good      = Color.FromArgb(22, 163,  74);
            Warm      = Color.FromArgb(234, 160,  12);
            Danger    = Color.FromArgb(220,  52,  52);
        }

        public static T Track<T>(T control, Role role) where T : Control
        {
            Tracked.Add(new KeyValuePair<WeakReference, Role>(new WeakReference(control), role));
            Style(control, role);
            return control;
        }

        private static void Style(Control c, Role role)
        {
            switch (role)
            {
                case Role.Page:    c.BackColor = Page;    c.ForeColor = Ink;   break;
                case Role.Surface: c.BackColor = Surface; c.ForeColor = Ink;   break;
                case Role.Ink:     c.ForeColor = Ink;   break;
                case Role.Muted:   c.ForeColor = Muted; break;
                case Role.Input:   c.BackColor = Field;   c.ForeColor = Ink;   break;
                case Role.List:    c.BackColor = Surface; c.ForeColor = Ink; c.Invalidate(); break;
                case Role.Line:    c.BackColor = Line;   break;
            }
        }

        public static Font Font(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font("Segoe UI", size, style);
        }

        public static float Scale
        {
            get { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
        }

        public static void StyleList(ListView list)
        {
            Track(list, Role.List);
            list.BorderStyle = BorderStyle.None;
            list.OwnerDraw = true;
            list.FullRowSelect = true;
            list.GridLines = false;
            list.SmallImageList = new ImageList { ImageSize = new Size(1, (int)Math.Round(34 * Scale)) };
            list.DrawColumnHeader += (sender, e) =>
            {
                using (var back = new SolidBrush(Surface)) e.Graphics.FillRectangle(back, e.Bounds);
                using (var pen = new Pen(Line)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                var area = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, e.Bounds.Width - 12, e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, Font(9, FontStyle.Bold), area, Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            list.DrawItem += (sender, e) => { };
            list.DrawSubItem += (sender, e) =>
            {
                using (var back = new SolidBrush(e.Item.Selected ? AccentTint : Surface)) e.Graphics.FillRectangle(back, e.Bounds);
                using (var pen = new Pen(Line)) e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                var area = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, e.Bounds.Width - 12, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.SubItem.Text, list.Font, area, e.ColumnIndex == 0 ? Ink : Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        public static void StyleInput(TextBox box)
        {
            box.BorderStyle = BorderStyle.None;
            Track(box, Role.Input);
        }

        public static void StyleCombo(ComboBox box)
        {
            Track(box, Role.Input);
            box.FlatStyle = FlatStyle.Flat;
            box.DrawMode = DrawMode.OwnerDrawFixed;
            box.ItemHeight = (int)Math.Round(26 * Scale);
            box.DrawItem += (sender, e) =>
            {
                if (e.Index < 0) return;
                bool hot = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var back = new SolidBrush(hot ? AccentTint : Field)) e.Graphics.FillRectangle(back, e.Bounds);
                TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), box.Font,
                    new Rectangle(e.Bounds.Left + 4, e.Bounds.Top, e.Bounds.Width - 4, e.Bounds.Height), hot ? Accent : Ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static void StyleTitleBar(Form form)
        {
            try
            {
                int dark = Dark ? 1 : 0;
                if (form.IsHandleCreated) DwmSetWindowAttribute(form.Handle, 20, ref dark, 4);
            }
            catch (Exception) { }
        }
    }

    // Công tắc bật/tắt phẳng hiện đại — track có gradient, knob có shadow.
    internal sealed class FlatToggle : Control
    {
        private bool isChecked;
        public event EventHandler CheckedChanged;
        public bool FitText { get; set; }

        public FlatToggle()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Anchor = AnchorStyles.Left | AnchorStyles.Right;
            Cursor = Cursors.Hand;
            Height = (int)Math.Round(34 * Theme.Scale);
            Margin = new Padding(0, 2, 0, 2);
            AccessibleRole = AccessibleRole.CheckButton;
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Checked
        {
            get { return isChecked; }
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public override string Text { get { return base.Text; } set { base.Text = value; AccessibleName = value; Invalidate(); } }

        public override Size GetPreferredSize(Size proposed)
        {
            int text = Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Font).Width + Scale(10);
            return new Size(Scale(46) + text, Math.Max(Scale(30), Font.Height + 12));
        }

        private int Scale(int value) { return (int)Math.Round(value * Theme.Scale); }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; Focus(); }

        private void Fit() { if (FitText && Text.Length > 0) Size = GetPreferredSize(Size.Empty); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); Fit(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Fit(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Control back = Parent;
            g.Clear(back != null ? back.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int w = Scale(44), h = Scale(24), top = (Height - h) / 2;
            int left = Text.Length == 0 ? Width - w - 1 : 1;
            var track = new Rectangle(left, top, w, h);
            int r = h / 2;

            // Màu viền/nền khi tắt: xám trung tính, rõ ràng
            Color offBorder = Theme.Dark ? Color.FromArgb(110, 115, 128) : Color.FromArgb(160, 166, 178);
            Color offFill   = Theme.Dark ? Color.FromArgb(48, 48, 58)    : Color.FromArgb(228, 230, 236);

            using (var path = Theme.Round(track, r))
            {
                if (isChecked)
                {
                    Color c1 = Enabled ? Theme.Accent     : Theme.Line;
                    Color c2 = Enabled ? Theme.AccentDark : Theme.Line;
                    using (var brush = new LinearGradientBrush(track, c1, c2, LinearGradientMode.Horizontal))
                        g.FillPath(brush, path);
                }
                else
                {
                    using (var brush = new SolidBrush(Enabled ? offFill : Theme.Field))
                        g.FillPath(brush, path);
                    using (var pen = new Pen(Enabled ? offBorder : Theme.Line, 1.6f))
                        g.DrawPath(pen, path);
                }
            }

            // Knob
            int knobSize = h - Scale(isChecked ? 6 : 8);
            int knobX    = isChecked ? track.Right - knobSize - Scale(3) : track.Left + Scale(4);
            int knobY    = top + (h - knobSize) / 2;

            // Màu knob: trắng khi bật, xám vừa khi tắt (phân biệt được với cả 2 theme)
            Color knobFill = isChecked
                ? (Theme.Dark ? Color.FromArgb(16, 20, 32) : Color.White)
                : (Enabled
                    ? (Theme.Dark ? Color.FromArgb(190, 194, 206) : Color.FromArgb(130, 136, 150))
                    : Theme.Line);

            // Soft shadow
            if (Enabled)
                using (var brush = new SolidBrush(Color.FromArgb(30, 0, 0, 0)))
                    g.FillEllipse(brush, knobX - 1, knobY + 1, knobSize + 1, knobSize + 1);

            using (var brush = new SolidBrush(knobFill))
                g.FillEllipse(brush, knobX, knobY, knobSize, knobSize);

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Accent) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            if (Text.Length == 0) return;
            var area = new Rectangle(track.Right + Scale(10), 0, Width - track.Right - Scale(10), Height);
            TextRenderer.DrawText(g, Text, Font, area, Enabled ? Theme.Ink : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Nút phẳng bo tròn, hover có hiệu ứng màu.
    internal sealed class FlatButton : Button
    {
        private readonly bool primary;

        public FlatButton(string text, bool primary = false)
        {
            this.primary = primary;
            Text = text;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            MinimumSize = new Size(0, (int)Math.Round(34 * Theme.Scale));
            Margin = new Padding(0, 3, 8, 3);
            Padding = new Padding(14, 3, 14, 3);
            Cursor = Cursors.Hand;
            FlatAppearance.BorderSize = 0;
            Restyle();
            EventHandler restyle = (sender, e) => Restyle();
            Theme.Changed += restyle;
            Disposed += (sender, e) => Theme.Changed -= restyle;
        }

        private void Restyle()
        {
            if (!Enabled) { BackColor = Theme.Line; ForeColor = Theme.Muted; return; }
            BackColor = primary ? Theme.Accent : Theme.Field;
            ForeColor = primary ? (Theme.Dark ? Color.FromArgb(16, 20, 30) : Color.White) : Theme.Ink;
            FlatAppearance.MouseOverBackColor  = primary ? Theme.AccentDark : (Theme.Dark ? Color.FromArgb(68, 68, 78) : Color.FromArgb(220, 225, 234));
            FlatAppearance.MouseDownBackColor  = primary ? Theme.AccentDark : (Theme.Dark ? Color.FromArgb(80, 80, 90) : Color.FromArgb(206, 213, 224));
        }

        public void Highlight(bool selected)
        {
            BackColor = selected ? Theme.Accent : Theme.Field;
            ForeColor = selected ? (Theme.Dark ? Color.FromArgb(16, 20, 30) : Color.White) : Theme.Ink;
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Restyle(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Bo tròn 6 px cho FlatButton
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = ClientRectangle;
            using (var path = Theme.Round(new Rectangle(rect.X, rect.Y, rect.Width - 1, rect.Height - 1), (int)Math.Round(6 * Theme.Scale)))
            using (var brush = new SolidBrush(BackColor)) g.FillPath(brush, path);
            TextRenderer.DrawText(g, Text, Font, rect, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    // Thanh chọn một trong vài mục, như nút V/E — hỗ trợ màu riêng mỗi item.
    internal sealed class Segmented : Control
    {
        private string[] items = new string[0];
        private int selected = -1;
        public Color[] ActiveColors;
        public event EventHandler SelectedChanged;

        public Segmented(params string[] items)
        {
            this.items = items;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = (int)Math.Round(38 * Theme.Scale);
            Margin = new Padding(0, 3, 8, 3);
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (selected == value) return;
                selected = value;
                Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        public override Size GetPreferredSize(Size proposed)
        {
            int width = 8;
            foreach (string item in items) width += TextRenderer.MeasureText(item, Font).Width + (int)Math.Round(36 * Theme.Scale);
            return new Size(width, Height);
        }

        private Rectangle Cell(int index)
        {
            int pad = (int)Math.Round(3 * Theme.Scale);
            int w = (Width - pad * 2) / Math.Max(1, items.Length);
            return new Rectangle(pad + index * w, pad, w, Height - pad * 2);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled) return;
            for (int i = 0; i < items.Length; i++) if (Cell(i).Contains(e.Location)) { SelectedIndex = i; Focus(); return; }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left  && selected > 0)             SelectedIndex = selected - 1;
            else if (e.KeyCode == Keys.Right && selected < items.Length - 1) SelectedIndex = selected + 1;
            base.OnKeyDown(e);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnGotFocus(EventArgs e)        { base.OnGotFocus(e);        Invalidate(); }
        protected override void OnLostFocus(EventArgs e)       { base.OnLostFocus(e);       Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Track nền
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10))
            using (var brush = new SolidBrush(Theme.Field)) g.FillPath(brush, path);

            for (int i = 0; i < items.Length; i++)
            {
                var cell = Cell(i);
                bool on = i == selected;
                if (on)
                {
                    Color baseColor = ActiveColors != null && i < ActiveColors.Length ? ActiveColors[i] : Theme.Accent;
                    int alpha = Enabled ? 255 : 160;
                    Color fillColor = Color.FromArgb(alpha, baseColor);
                    using (var path = Theme.Round(cell, 7))
                    {
                        // Shadow dưới item active
                        var shadow = new Rectangle(cell.Left + 1, cell.Top + 2, cell.Width - 1, cell.Height);
                        using (var sPath = Theme.Round(shadow, 7))
                        using (var sBrush = new SolidBrush(Color.FromArgb(28, 0, 0, 0))) g.FillPath(sBrush, sPath);
                        using (var brush = new SolidBrush(fillColor)) g.FillPath(brush, path);
                    }
                }

                // Text
                Color text;
                if (on) text = Color.FromArgb(Enabled ? 255 : 180, Theme.Dark ? Color.FromArgb(16, 20, 30) : Color.White);
                else    text = Theme.Muted;
                TextRenderer.DrawText(g, items[i], Font, cell, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Accent) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    // Một dòng cài đặt: tiêu đề, mô tả và điều khiển ở bên phải.
    // Region bo tròn 8px để góc trong suốt so với nền cha.
    internal sealed class SettingRow : Panel
    {
        private readonly Label title       = new Label { AutoSize = false, UseMnemonic = false };
        private readonly Label description = new Label { AutoSize = false, UseMnemonic = false };
        private readonly Control right;
        private readonly int rightWidth;
        private bool hot;

        public SettingRow(string titleText, string descriptionText, Control right = null, int rightWidth = 0)
        {
            this.right = right;
            this.rightWidth = rightWidth;
            DoubleBuffered = true;
            Dock = DockStyle.Top;
            Margin = new Padding(0, 0, 0, 5);

            title.Text = titleText;
            title.Font = Theme.Font(10.5f);
            description.Text = descriptionText ?? "";
            description.Font = Theme.Font(9f);
            Theme.Track(title, Role.Ink);
            Theme.Track(description, Role.Muted);
            Theme.Track(this, Role.Surface);
            title.BackColor = description.BackColor = Color.Transparent;

            Controls.Add(title);
            Controls.Add(description);
            if (right != null)
            {
                right.Dock = DockStyle.None;
                right.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                if (right is FlatToggle || right is FlatButton || right is Segmented) right.Margin = Padding.Empty;
                Controls.Add(right);
            }
            if (right is FlatToggle)
                title.Click += (sender, e) => ((FlatToggle)right).Checked = !((FlatToggle)right).Checked;

            EventHandler refresh = (sender, e) => { ApplyRegion(); Invalidate(); };
            Theme.Changed += refresh;
            Disposed += (sender, e) => Theme.Changed -= refresh;
            Relayout();
        }

        // Region bo tròn — Windows sẽ không vẽ ngoài vùng này, góc tự động trong suốt.
        // Giữ lại 1px ngoài cùng để border vẽ được đầy đủ.
        private void ApplyRegion()
        {
            if (Width > 1 && Height > 1)
                Region = new Region(Theme.Round(new Rectangle(1, 1, Width - 2, Height - 2), 7));
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true;  Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnResize(EventArgs e)     { base.OnResize(e); Relayout(); ApplyRegion(); }

        private void Relayout()
        {
            float k = Theme.Scale;
            int pad  = (int)Math.Round(16 * k);
            int vpad = (int)Math.Round(14 * k);
            int rw = 0, rh = 0;
            if (right != null)
            {
                Size preferred = right.GetPreferredSize(Size.Empty);
                rw = rightWidth > 0 ? (int)Math.Round(rightWidth * k) : preferred.Width;
                rh = preferred.Height;
                if (right is Segmented) rh = (int)Math.Round(38 * k);
                right.Size = new Size(rw, rh);
            }
            int textWidth = Math.Max(60, Width - pad * 2 - (rw > 0 ? rw + pad : 0));
            int th = TextRenderer.MeasureText(title.Text, title.Font).Height;
            int dh = description.Text.Length == 0 ? 0 :
                TextRenderer.MeasureText(description.Text, description.Font, new Size(textWidth, 0),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            title.SetBounds(pad, vpad, textWidth, th);
            description.SetBounds(pad, vpad + th + 2, textWidth, dh);
            int height = Math.Max(vpad * 2 + th + (dh > 0 ? dh + 2 : 0), rh + vpad * 2);
            if (Height != height) Height = height;
            if (right != null) right.Location = new Point(Width - pad - rw, (height - rh) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBg = Parent != null ? Parent.BackColor : Theme.Page;
            g.Clear(parentBg);

            var rect = new Rectangle(1, 1, Width - 2, Height - 2);
            Color fill = hot
                ? (Theme.Dark ? Color.FromArgb(52, 52, 62) : Color.FromArgb(250, 251, 255))
                : Theme.Surface;

            // Drop shadow nhẹ (chỉ chế độ sáng mới cần)
            if (!Theme.Dark)
            {
                var shadow = new Rectangle(2, 3, Width - 3, Height - 2);
                using (var path = Theme.Round(shadow, 7))
                using (var brush = new SolidBrush(Color.FromArgb(18, 0, 0, 0)))
                    g.FillPath(brush, path);
            }

            using (var path = Theme.Round(rect, 7))
            using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);

            // Border tương phản cao hơn
            Color borderColor = Theme.Dark
                ? Color.FromArgb(72, 72, 84)
                : Color.FromArgb(206, 210, 220);
            using (var path = Theme.Round(rect, 7))
            using (var pen = new Pen(borderColor, 1f)) g.DrawPath(pen, path);
        }
    }

    // Mục điều hướng bên trái: indicator pill, hover mượt.
    internal sealed class NavButton : Control
    {
        private readonly string glyph;
        private bool selected, hot;

        public NavButton(string glyph, string text)
        {
            this.glyph = glyph;
            Text = text;
            AccessibleName = text;
            AccessibleRole = AccessibleRole.PushButton;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = (int)Math.Round(42 * Theme.Scale);
            Margin = new Padding(0, 1, 0, 1);
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        public bool Selected { get { return selected; } set { if (selected != value) { selected = value; Invalidate(); } } }

        protected override void OnMouseEnter(EventArgs e) { hot = true;  Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e)   { base.OnGotFocus(e);  Invalidate(); }
        protected override void OnLostFocus(EventArgs e)  { base.OnLostFocus(e); Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Page);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = Theme.Scale;
            var body = new Rectangle(0, 0, Width - 1, Height - 1);

            // Nền hover / selected
            if (selected || hot)
            {
                Color bg = selected ? Theme.AccentTint : (Theme.Dark ? Color.FromArgb(48, 48, 56) : Color.FromArgb(236, 238, 244));
                using (var path = Theme.Round(body, 8))
                using (var brush = new SolidBrush(bg)) g.FillPath(brush, path);
            }

            // Indicator pill bên trái khi selected
            if (selected)
            {
                int ph = (int)Math.Round(Height * 0.44f);
                int py = (Height - ph) / 2;
                int pw = (int)Math.Max(3, 3 * k);
                var pill = new Rectangle(2, py, pw, ph);
                using (var path = Theme.Round(pill, pw / 2))
                using (var brush = new SolidBrush(Theme.Accent)) g.FillPath(brush, path);
            }

            Color textColor = selected ? Theme.Accent : (hot ? Theme.Ink : Theme.Ink);

            // Icon
            using (var icons = new Font("Segoe MDL2 Assets", 11.5f))
                TextRenderer.DrawText(g, glyph, icons,
                    new Rectangle((int)(14 * k), 0, (int)(28 * k), Height), textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);

            // Label
            using (var font = new Font("Segoe UI", 9.8f, selected ? FontStyle.Bold : FontStyle.Regular))
                TextRenderer.DrawText(g, Text, font,
                    new Rectangle((int)(48 * k), 0, Width - (int)(52 * k), Height), textColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Accent) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, body);
        }
    }

    // Trang cuộn gồm tiêu đề lớn, tiêu đề nhóm và các dòng cài đặt.
    internal class SettingsPage : Panel
    {
        private readonly TableLayoutPanel table = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, Margin = Padding.Empty
        };
        private int row;

        public SettingsPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(table);
            Theme.Track(table, Role.Page);
            Theme.Track(this, Role.Page);
        }

        protected void Section(string text)
        {
            var label = new Label
            {
                Text = text, AutoSize = true,
                Font = Theme.Font(9.5f, FontStyle.Bold),
                Margin = new Padding(2, row == 0 ? 4 : 18, 0, 6)
            };
            Theme.Track(label, Role.Muted);
            AddRow(label);
        }

        protected SettingRow Row(string title, string description, Control right = null, int rightWidth = 0)
        {
            var item = new SettingRow(title, description, right, rightWidth);
            AddRow(item);
            return item;
        }

        protected void AddRow(Control control)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowCount = row + 1;
            control.Dock = DockStyle.Top;
            table.Controls.Add(control, 0, row++);
        }

        protected static FlatToggle Switch() { return new FlatToggle(); }
    }
}
