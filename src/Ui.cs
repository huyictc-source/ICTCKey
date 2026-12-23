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

    // Bảng màu sáng/tối và bộ điều khiển phẳng bo góc kiểu Windows 11.
    internal static class Theme
    {
        public static Color Ink, Muted, Accent, AccentDark, AccentTint, Page, Surface, Field, FieldHover, Line, Good, Warm, Danger;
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
            Accent = dark ? Color.FromArgb(76, 194, 255) : Color.FromArgb(0, 103, 192);
            AccentDark = dark ? Color.FromArgb(116, 208, 255) : Color.FromArgb(0, 84, 160);
            AccentTint = dark ? Color.FromArgb(38, 56, 78) : Color.FromArgb(228, 238, 250);
            Ink = dark ? Color.FromArgb(244, 244, 246) : Color.FromArgb(26, 29, 36);
            Muted = dark ? Color.FromArgb(166, 170, 180) : Color.FromArgb(96, 104, 118);
            Page = dark ? Color.FromArgb(32, 32, 36) : Color.FromArgb(243, 244, 247);
            Surface = dark ? Color.FromArgb(44, 44, 50) : Color.White;
            Field = dark ? Color.FromArgb(54, 54, 62) : Color.FromArgb(247, 248, 250);
            FieldHover = dark ? Color.FromArgb(66, 66, 76) : Color.FromArgb(236, 239, 244);
            Line = dark ? Color.FromArgb(68, 68, 78) : Color.FromArgb(224, 227, 234);
            Good = Color.FromArgb(22, 163, 74);
            Warm = Color.FromArgb(234, 160, 12);
            Danger = Color.FromArgb(220, 60, 60);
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
                case Role.Page: c.BackColor = Page; c.ForeColor = Ink; break;
                case Role.Surface: c.BackColor = Surface; c.ForeColor = Ink; break;
                case Role.Ink: c.ForeColor = Ink; break;
                case Role.Muted: c.ForeColor = Muted; break;
                case Role.Input: c.BackColor = Field; c.ForeColor = Ink; break;
                case Role.List: c.BackColor = Surface; c.ForeColor = Ink; c.Invalidate(); break;
                case Role.Line: c.BackColor = Line; break;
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

        public static int Px(int value) { return (int)Math.Round(value * Scale); }

        public static Color OnAccent { get { return Dark ? Color.FromArgb(20, 24, 32) : Color.White; } }

        public static void StyleList(ListView list)
        {
            Track(list, Role.List);
            list.BorderStyle = BorderStyle.None;
            list.OwnerDraw = true;
            list.FullRowSelect = true;
            list.GridLines = false;
            list.SmallImageList = new ImageList { ImageSize = new Size(1, Px(30)) };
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
            box.ItemHeight = Px(26);
            box.DrawItem += (sender, e) =>
            {
                if (e.Index < 0) return;
                bool hot = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var back = new SolidBrush(hot ? AccentTint : Field)) e.Graphics.FillRectangle(back, e.Bounds);
                TextRenderer.DrawText(e.Graphics, box.GetItemText(box.Items[e.Index]), box.Font,
                    new Rectangle(e.Bounds.Left + 6, e.Bounds.Top, e.Bounds.Width - 6, e.Bounds.Height), hot ? Accent : Ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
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

    // Thẻ bo góc nền trắng/tối có viền 1px tinh tế.
    internal sealed class FlatCard : Panel
    {
        public int Radius = 8;

        public FlatCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Theme.Track(this, Role.Surface);
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Page);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Theme.Round(rect, Theme.Px(Radius)))
            using (var fill = new SolidBrush(Theme.Surface))
            using (var pen = new Pen(Theme.Line, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }
        }
    }

    // Hộp kiểm bo góc phẳng kiểu Windows 11.
    internal sealed class FlatCheckBox : Control
    {
        private bool isChecked, hot;
        public bool FitText { get; set; }
        public event EventHandler CheckedChanged;

        public FlatCheckBox(string text = "")
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = text;
            Height = Theme.Px(28);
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
            int w = Theme.Px(28) + (Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + Theme.Px(10));
            return new Size(w, Math.Max(Theme.Px(26), Font.Height + Theme.Px(8)));
        }

        private void Fit() { if (FitText) Size = GetPreferredSize(Size.Empty); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); Fit(); }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; Focus(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int box = Theme.Px(18);
            int top = (Height - box) / 2;
            var rect = new Rectangle(1, top, box, box);
            using (var path = Theme.Round(rect, Theme.Px(4)))
            {
                if (isChecked)
                {
                    Color fill = !Enabled ? Theme.Line : hot ? Theme.AccentDark : Theme.Accent;
                    using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                    using (var pen = new Pen(Theme.OnAccent, Math.Max(1.6f, 1.8f * Theme.Scale))
                    { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        g.DrawLines(pen, new[]
                        {
                            new PointF(rect.Left + box * 0.24f, rect.Top + box * 0.52f),
                            new PointF(rect.Left + box * 0.43f, rect.Top + box * 0.72f),
                            new PointF(rect.Left + box * 0.78f, rect.Top + box * 0.30f)
                        });
                    }
                }
                else
                {
                    using (var brush = new SolidBrush(hot ? Theme.FieldHover : Theme.Surface)) g.FillPath(brush, path);
                    Color border = !Enabled ? Theme.Line : hot ? Theme.Accent : (Theme.Dark ? Color.FromArgb(128, 132, 144) : Color.FromArgb(148, 156, 170));
                    using (var pen = new Pen(border, 1.25f)) g.DrawPath(pen, path);
                }
            }
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Accent) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (Text.Length == 0) return;
            int left = rect.Right + Theme.Px(8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Width - left, Height),
                Enabled ? Theme.Ink : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Nút chọn tròn phẳng kiểu Windows 11.
    internal sealed class FlatRadio : Control
    {
        private bool isChecked, hot;
        public bool FitText { get; set; }
        public event EventHandler CheckedChanged;

        public FlatRadio(string text = "")
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Text = text;
            Height = Theme.Px(26);
            AccessibleRole = AccessibleRole.RadioButton;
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
                if (isChecked && Parent != null)
                {
                    foreach (Control sibling in Parent.Controls)
                    {
                        var radio = sibling as FlatRadio;
                        if (radio != null && radio != this && radio.isChecked) radio.Checked = false;
                    }
                }
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        public override string Text { get { return base.Text; } set { base.Text = value; AccessibleName = value; Invalidate(); } }

        public override Size GetPreferredSize(Size proposed)
        {
            int w = Theme.Px(28) + TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width + Theme.Px(10);
            return new Size(w, Math.Max(Theme.Px(26), Font.Height + Theme.Px(6)));
        }

        private void Fit() { if (FitText) Size = GetPreferredSize(Size.Empty); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Fit(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); Fit(); }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = true; Focus(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = true; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Theme.Px(18);
            int top = (Height - d) / 2;
            var rect = new Rectangle(1, top, d, d);
            if (isChecked)
            {
                using (var brush = new SolidBrush(Enabled ? Theme.Accent : Theme.Line)) g.FillEllipse(brush, rect);
                int dot = Theme.Px(8);
                using (var inner = new SolidBrush(Theme.OnAccent))
                    g.FillEllipse(inner, rect.Left + (d - dot) / 2f, rect.Top + (d - dot) / 2f, dot, dot);
            }
            else
            {
                using (var brush = new SolidBrush(hot ? Theme.FieldHover : Theme.Surface)) g.FillEllipse(brush, rect);
                Color border = !Enabled ? Theme.Line : hot ? Theme.Accent : (Theme.Dark ? Color.FromArgb(128, 132, 144) : Color.FromArgb(148, 156, 170));
                using (var pen = new Pen(border, 1.35f)) g.DrawEllipse(pen, rect);
            }
            int left = rect.Right + Theme.Px(8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Width - left, Height),
                Enabled ? Theme.Ink : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // Nút phẳng bo góc, có thể kèm biểu tượng Segoe MDL2 Assets.
    internal sealed class FlatButton : Button
    {
        private readonly bool primary;
        private readonly string glyph;
        private bool hot, down;

        public FlatButton(string text, bool primary = false, string glyph = null)
        {
            this.primary = primary;
            this.glyph = glyph;
            Text = text;
            AccessibleName = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            Height = Theme.Px(34);
            Width = PreferredWidth();
            Margin = new Padding(0, 2, 8, 2);
            Cursor = Cursors.Hand;
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        private int PreferredWidth()
        {
            int textW = Text.Length == 0 ? 0 : TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
            int iconW = String.IsNullOrEmpty(glyph) ? 0 : Theme.Px(20);
            int gap = !String.IsNullOrEmpty(glyph) && Text.Length > 0 ? Theme.Px(6) : 0;
            return Math.Max(Theme.Px(34), textW + iconW + gap + Theme.Px(28));
        }

        private void FitIfFree() { if (Dock == DockStyle.None) Width = Math.Max(Width, PreferredWidth()); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitIfFree(); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); FitIfFree(); }

        public override Size GetPreferredSize(Size proposed)
        {
            return new Size(PreferredWidth(), Theme.Px(34));
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Page);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill, border, fg;
            if (!Enabled)
            {
                fill = Theme.Field;
                border = Theme.Line;
                fg = Theme.Muted;
            }
            else if (primary)
            {
                fill = down || hot ? Theme.AccentDark : Theme.Accent;
                border = fill;
                fg = Theme.OnAccent;
            }
            else
            {
                fill = down ? Theme.AccentTint : hot ? Theme.FieldHover : Theme.Surface;
                border = hot ? Theme.Accent : Theme.Line;
                fg = Theme.Ink;
            }
            using (var path = Theme.Round(rect, Theme.Px(6)))
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(border, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }

            if (String.IsNullOrEmpty(glyph))
            {
                TextRenderer.DrawText(g, Text, Font, rect, fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else if (String.IsNullOrEmpty(Text))
            {
                using (var iconFont = new Font("Segoe MDL2 Assets", 10.5f))
                    TextRenderer.DrawText(g, glyph, iconFont, rect, fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else
            {
                int textW = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPrefix).Width;
                int iconW = Theme.Px(16);
                int gap = Theme.Px(6);
                int startX = (Width - (iconW + gap + textW)) / 2;
                using (var iconFont = new Font("Segoe MDL2 Assets", 9.5f))
                    TextRenderer.DrawText(g, glyph, iconFont, new Rectangle(startX, 0, iconW, Height), fg,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(startX + iconW + gap, 0, textW + 6, Height), fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            if (Focused && ShowFocusCues)
                using (var pen = new Pen(primary ? Theme.OnAccent : Theme.Accent) { DashStyle = DashStyle.Dot })
                    g.DrawRectangle(pen, 3, 3, Width - 7, Height - 7);
        }
    }

    // Thanh thẻ ngang trên cùng.
    internal sealed class FlatTabBar : Control
    {
        private readonly string[] glyphs;
        private readonly string[] titles;
        private Rectangle[] rects;
        private int selected;
        private int hovered = -1;
        public event EventHandler SelectedChanged;

        public FlatTabBar(string[] glyphs, string[] titles)
        {
            this.glyphs = glyphs;
            this.titles = titles;
            rects = new Rectangle[titles.Length];
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = Theme.Px(38);
            EventHandler repaint = (sender, e) => Invalidate();
            Theme.Changed += repaint;
            Disposed += (sender, e) => Theme.Changed -= repaint;
        }

        public int SelectedIndex
        {
            get { return selected; }
            set
            {
                if (value < 0 || value >= titles.Length || selected == value) return;
                selected = value;
                Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        private void ComputeRects()
        {
            int x = Theme.Px(6);
            for (int i = 0; i < titles.Length; i++)
            {
                int textW = TextRenderer.MeasureText(titles[i], Theme.Font(9.5f, FontStyle.Bold)).Width;
                int w = Theme.Px(38) + textW;
                rects[i] = new Rectangle(x, Theme.Px(2), w, Height - Theme.Px(2));
                x += w + Theme.Px(4);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = -1;
            for (int i = 0; i < rects.Length; i++) if (rects[i].Contains(e.Location)) { hit = i; break; }
            if (hit != hovered) { hovered = hit; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { if (hovered != -1) { hovered = -1; Invalidate(); } base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            for (int i = 0; i < rects.Length; i++)
                if (rects[i].Contains(e.Location)) { SelectedIndex = i; Focus(); return; }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left && selected > 0) SelectedIndex = selected - 1;
            else if (e.KeyCode == Keys.Right && selected < titles.Length - 1) SelectedIndex = selected + 1;
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            ComputeRects();
            var g = e.Graphics;
            g.Clear(Theme.Page);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int r = Theme.Px(7);
            for (int i = 0; i < titles.Length; i++)
            {
                var box = rects[i];
                bool active = i == selected;
                if (active)
                {
                    using (var path = TopRounded(box, r))
                    using (var fill = new SolidBrush(Theme.Surface))
                    using (var pen = new Pen(Theme.Line, 1f))
                    {
                        g.FillPath(fill, path);
                        g.DrawPath(pen, path);
                    }
                    // Xóa đường viền đáy để liền mạch với thẻ nội dung bên dưới.
                    using (var cover = new SolidBrush(Theme.Surface))
                        g.FillRectangle(cover, box.Left + 1, box.Bottom - 2, box.Width - 2, 3);
                    // Vạch xanh nhấn phía trên thẻ đang chọn.
                    int barW = box.Width - Theme.Px(22);
                    int barH = Math.Max(2, Theme.Px(3));
                    using (var barPath = Theme.Round(new Rectangle(box.Left + (box.Width - barW) / 2, box.Top + 1, barW, barH), 1))
                    using (var brush = new SolidBrush(Theme.Accent)) g.FillPath(brush, barPath);
                }
                else if (i == hovered)
                {
                    using (var path = TopRounded(box, r))
                    using (var fill = new SolidBrush(Theme.FieldHover)) g.FillPath(fill, path);
                }

                Color fg = active ? Theme.Ink : Theme.Muted;
                Color iconColor = active ? Theme.Accent : Theme.Muted;
                int iconX = box.Left + Theme.Px(11);
                using (var iconFont = new Font("Segoe MDL2 Assets", 9.5f))
                    TextRenderer.DrawText(g, glyphs[i], iconFont, new Rectangle(iconX, box.Top + 2, Theme.Px(18), box.Height - 2),
                        iconColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                using (var font = Theme.Font(9.5f, active ? FontStyle.Bold : FontStyle.Regular))
                    TextRenderer.DrawText(g, titles[i], font, new Rectangle(iconX + Theme.Px(21), box.Top + 2, box.Width - Theme.Px(34), box.Height - 2),
                        fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private static GraphicsPath TopRounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.Left, r.Top, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            path.AddLine(r.Right, r.Bottom, r.Left, r.Bottom);
            path.CloseFigure();
            return path;
        }
    }

    // Thanh chọn phân đoạn gọn (Sáng / Tối / Hệ thống, hoặc Mẫu / Rà soát / Hệ sinh thái).
    internal sealed class Segmented : Control
    {
        private readonly string[] items;
        private int selected;
        public event EventHandler SelectedChanged;

        public Segmented(params string[] items)
        {
            this.items = items;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = Theme.Px(32);
            Margin = new Padding(0, 2, 8, 2);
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
            foreach (string item in items) width += TextRenderer.MeasureText(item, Font).Width + Theme.Px(26);
            return new Size(width, Height);
        }

        private Rectangle Cell(int index)
        {
            int pad = Theme.Px(3);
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
            if (e.KeyCode == Keys.Left && selected > 0) SelectedIndex = selected - 1;
            else if (e.KeyCode == Keys.Right && selected < items.Length - 1) SelectedIndex = selected + 1;
            base.OnKeyDown(e);
        }

        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.Px(6)))
            using (var brush = new SolidBrush(Theme.Field))
            using (var pen = new Pen(Theme.Line, 1f))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            for (int i = 0; i < items.Length; i++)
            {
                var cell = Cell(i);
                bool on = i == selected;
                if (on)
                    using (var path = Theme.Round(cell, Theme.Px(5)))
                    using (var brush = new SolidBrush(Enabled ? Theme.Accent : Theme.Line)) g.FillPath(brush, path);
                Color text = !Enabled ? Theme.Muted : on ? Theme.OnAccent : Theme.Muted;
                TextRenderer.DrawText(g, items[i], Font, cell, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }
}
