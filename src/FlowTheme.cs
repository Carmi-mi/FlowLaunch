using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class FlowTheme
    {
        // Initialize only on first use, after Program has established DPI awareness.
        static FlowTheme() { }
        internal static readonly Color Background = Color.FromArgb(246,248,250);
        internal static readonly Color Panel = Color.White;
        internal static readonly Color Sidebar = Color.FromArgb(242,246,248);
        internal static readonly Color Input = Color.White;
        internal static readonly Color Preview = Color.FromArgb(241,245,249);
        internal static readonly Color Hover = Color.FromArgb(232,244,245);
        internal static readonly Color Gold = Color.FromArgb(22,140,152);
        internal static readonly Color GoldLight = Color.FromArgb(18,118,131);
        internal static readonly Color Border = Color.FromArgb(220,227,232);
        internal static readonly Color InputBorder = Color.FromArgb(199,209,217);
        internal static readonly Color HoverBorder = Color.FromArgb(116,163,173);
        internal static readonly Color Divider = Color.FromArgb(226,232,238);
        internal static readonly Color WindowBorder = Color.FromArgb(194,205,214);
        internal static readonly Color Ink = Color.FromArgb(23,43,58);
        internal static readonly Color Secondary = Color.FromArgb(72,88,103);
        internal static readonly Color Muted = Color.FromArgb(101,118,133);
        internal static readonly Color Teal = Color.FromArgb(22,140,152);
        internal static readonly Color Primary = Color.FromArgb(233,129,57);
        internal static readonly Color PrimaryHover = Color.FromArgb(220,116,42);
        internal static readonly Color PrimaryInk = Color.FromArgb(23,43,58);
        internal static readonly Color Danger = Color.FromArgb(176,53,60);
        internal static readonly Color DisabledInput = Color.FromArgb(242,245,247);
        internal static readonly Color DisabledInk = Color.FromArgb(131,145,156);
        internal static readonly Color Paper = Color.FromArgb(241,245,249);
        internal static readonly float Scale = ReadScale();
        internal const int CrestDiameter = 40;
        [DllImport("user32.dll")] private static extern uint GetDpiForSystem();
        private static float ReadScale()
        {
            try { uint dpi = GetDpiForSystem(); if (dpi >= 96) return dpi / 96f; }
            catch (EntryPointNotFoundException) { }
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }
        internal static IDisposable BatchLayout(params Control[] controls) { return new LayoutBatch(controls); }
        private sealed class LayoutBatch : IDisposable
        {
            private Control[] controls;
            internal LayoutBatch(Control[] controls) { this.controls = controls; foreach (var control in controls) control.SuspendLayout(); }
            public void Dispose()
            {
                if (controls == null) return;
                var batch = controls; controls = null;
                for (int i = batch.Length - 1; i >= 0; i--) if (!batch[i].IsDisposed) batch[i].ResumeLayout(false);
                foreach (var control in batch) if (!control.IsDisposed) control.PerformLayout();
            }
        }
        internal static int P(int value) { return (int)Math.Round(value * Scale); }
        internal static Color Blend(Color foreground, Color background, double opacity)
        { return Color.FromArgb((int)Math.Round(background.R + (foreground.R - background.R) * opacity), (int)Math.Round(background.G + (foreground.G - background.G) * opacity), (int)Math.Round(background.B + (foreground.B - background.B) * opacity)); }
        internal static Font Mono(float size) { return new Font("Consolas", size, FontStyle.Regular, GraphicsUnit.Point); }
        internal static void Badge(Graphics g, string text, Rectangle bounds)
        {
            using (var path = Round(bounds, P(5)))
            using (var fill = new SolidBrush(Hover)) g.FillPath(fill, path);
            using (var font = Mono(9.5f)) Text(g, text, font, Secondary, bounds, ContentAlignment.MiddleCenter);
        }
        internal static Font Font(float size, FontStyle style) { return new Font("Microsoft YaHei UI", size, style, GraphicsUnit.Point); }
        internal static Font Font(float size) { return Font(size, FontStyle.Regular); }
        internal static GraphicsPath Round(RectangleF rect, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
            GraphicsPath path = new GraphicsPath();
            if (d <= 0) { path.AddRectangle(rect); return path; }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure(); return path;
        }
        internal static Icon LoadIcon()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FlowLaunch.ico"))
            {
                if (stream == null) throw new FileNotFoundException("缺少 FlowLaunch 图标资源 FlowLaunch.ico。");
                return new Icon(stream, SystemInformation.IconSize);
            }
        }
        internal static Image LoadCrest()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("FlowMark.png"))
            {
                if (stream == null) throw new FileNotFoundException("缺少 FlowLaunch 徽标资源 FlowMark.png。");
                using (Image image = Image.FromStream(stream)) return new Bitmap(image);
            }
        }
        internal static void Crest(Graphics g, Image image, RectangleF bounds)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, bounds);
        }
        internal static void Text(Graphics g, string text, Font font, Color color, Rectangle bounds, ContentAlignment align)
        {
            TextFormatFlags flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.PreserveGraphicsClipping;
            if (align == ContentAlignment.MiddleCenter) flags |= TextFormatFlags.HorizontalCenter;
            else if (align == ContentAlignment.MiddleRight) flags |= TextFormatFlags.Right;
            TextRenderer.DrawText(g, text, font, bounds, color, flags);
        }
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] private static extern int SetWindowTheme(IntPtr hwnd, string app, string id);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        internal static void DarkWindow(Form window)
        { window.HandleCreated += delegate { int dark = 0; DwmSetWindowAttribute(window.Handle, 20, ref dark, 4); }; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, string text);
        internal static void Cue(TextBox input, string text) { input.HandleCreated += delegate { SendMessage(input.Handle, 0x1501, new IntPtr(1), text); }; }
        internal static void Dark(Control control)
        {
            control.HandleCreated += delegate { SetWindowTheme(control.Handle, "Explorer", null); };
            if (control is TextBoxBase || control is ListBox || control is ScrollableControl) FlowScrollbars.Attach(control);
        }
    }

    // Restyle only the native scrollbar surface. Windows keeps its hit targets,
    // scrolling, text selection, keyboard handling and accessibility implementation.
    internal sealed class FlowScrollbars : NativeWindow, IDisposable
    {
        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct BarInfo
        {
            internal int Size; internal NativeRect Bounds; internal int ArrowSize, ThumbStart, ThumbEnd, Reserved;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] internal uint[] State;
        }
        [StructLayout(LayoutKind.Sequential)] private struct ScrollInfo
        { internal int Size, Mask, Minimum, Maximum; internal uint Page; internal int Position, TrackPosition; }
        [DllImport("user32.dll")] private static extern bool GetScrollBarInfo(IntPtr window, int kind, ref BarInfo info);
        [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr window, int bar, ref ScrollInfo info);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
        [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        private static readonly ConditionalWeakTable<Control, FlowScrollbars> attached = new ConditionalWeakTable<Control, FlowScrollbars>();
        private readonly Control owner;
        private readonly Timer pulse = new Timer { Interval = 32 };
        private bool painting, disposed;
        private int activeUntil;
        internal static void Attach(Control control) { attached.GetValue(control, value => new FlowScrollbars(value)); }
        private FlowScrollbars(Control owner)
        {
            this.owner = owner;
            owner.HandleCreated += Created; owner.HandleDestroyed += Destroyed; owner.Disposed += Disposed;
            owner.BackColorChanged += Repaint; owner.VisibleChanged += Repaint;
            pulse.Tick += delegate
            {
                PaintWindow();
                if (!OverBar() && unchecked(Environment.TickCount - activeUntil) >= 0) pulse.Stop();
            };
            if (owner.IsHandleCreated) AssignHandle(owner.Handle);
        }
        private void Created(object sender, EventArgs e) { if (Handle == IntPtr.Zero) AssignHandle(owner.Handle); }
        private void Destroyed(object sender, EventArgs e) { pulse.Stop(); if (Handle != IntPtr.Zero) ReleaseHandle(); }
        private void Disposed(object sender, EventArgs e) { Dispose(); }
        private void Repaint(object sender, EventArgs e) { PaintWindow(); }
        private bool ReadBar(bool vertical, out Rectangle bounds, out BarInfo info)
        {
            bounds = Rectangle.Empty; info = new BarInfo { Size = Marshal.SizeOf(typeof(BarInfo)), State = new uint[6] };
            NativeRect window;
            if (Handle == IntPtr.Zero || !GetWindowRect(Handle, out window) || !GetScrollBarInfo(Handle, vertical ? -5 : -6, ref info) || (info.State[0] & 0x18000) != 0) return false;
            bounds = Rectangle.FromLTRB(info.Bounds.Left - window.Left, info.Bounds.Top - window.Top, info.Bounds.Right - window.Left, info.Bounds.Bottom - window.Top);
            return bounds.Width > 0 && bounds.Height > 0;
        }
        private bool OverBar()
        {
            Rectangle bounds; BarInfo info;
            if (ReadBar(true, out bounds, out info) && Rectangle.FromLTRB(info.Bounds.Left, info.Bounds.Top, info.Bounds.Right, info.Bounds.Bottom).Contains(Cursor.Position)) return true;
            return ReadBar(false, out bounds, out info) && Rectangle.FromLTRB(info.Bounds.Left, info.Bounds.Top, info.Bounds.Right, info.Bounds.Bottom).Contains(Cursor.Position);
        }
        internal static Color ThumbColor(Color background, bool active)
        {
            Color ink = background.GetBrightness() > .5f ? Color.FromArgb(60, 57, 49) : Color.White;
            float amount = background.GetBrightness() > .5f ? (active ? .40f : .20f) : active ? .24f : .12f;
            return Color.FromArgb((int)(background.R + (ink.R - background.R) * amount), (int)(background.G + (ink.G - background.G) * amount), (int)(background.B + (ink.B - background.B) * amount));
        }
        private void PaintBar(Graphics g, bool vertical, Rectangle bounds, BarInfo info)
        {
            g.SmoothingMode = SmoothingMode.None;
            using (var background = new SolidBrush(owner.BackColor)) g.FillRectangle(background, bounds);
            var range = new ScrollInfo { Size = Marshal.SizeOf(typeof(ScrollInfo)), Mask = 3 };
            if (!GetScrollInfo(Handle, vertical ? 1 : 0, ref range) || (long)range.Maximum - range.Minimum + 1 <= range.Page || (info.State[3] & 0x8001) != 0 || info.ThumbEnd <= info.ThumbStart) return;
            bool active = Rectangle.FromLTRB(info.Bounds.Left, info.Bounds.Top, info.Bounds.Right, info.Bounds.Bottom).Contains(Cursor.Position) || (info.State[3] & 8) != 0;
            int thickness = Math.Min(vertical ? bounds.Width : bounds.Height, FlowTheme.P(active ? 6 : 4));
            Rectangle thumb = vertical ? new Rectangle(bounds.Left + (bounds.Width - thickness) / 2, bounds.Top + info.ThumbStart, thickness, info.ThumbEnd - info.ThumbStart)
                : new Rectangle(bounds.Left + info.ThumbStart, bounds.Top + (bounds.Height - thickness) / 2, info.ThumbEnd - info.ThumbStart, thickness);
            thumb.Intersect(bounds);
            if (thumb.Width <= 0 || thumb.Height <= 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = FlowTheme.Round(thumb, thickness / 2f))
            using (var brush = new SolidBrush(ThumbColor(owner.BackColor, active))) g.FillPath(brush, path);
        }
        private void PaintWindow()
        {
            if (painting || disposed || Handle == IntPtr.Zero || !owner.Visible) return;
            IntPtr dc = GetWindowDC(Handle);
            if (dc == IntPtr.Zero) return;
            try { PaintDC(dc); } finally { ReleaseDC(Handle, dc); }
        }
        private void PaintDC(IntPtr dc)
        {
            if (painting || disposed || Handle == IntPtr.Zero || dc == IntPtr.Zero) return;
            painting = true;
            try
            {
                using (var g = Graphics.FromHdc(dc))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Rectangle vertical, horizontal; BarInfo vi, hi;
                    bool hasVertical = ReadBar(true, out vertical, out vi), hasHorizontal = ReadBar(false, out horizontal, out hi);
                    if (hasVertical) PaintBar(g, true, vertical, vi);
                    if (hasHorizontal) PaintBar(g, false, horizontal, hi);
                    if (hasVertical && hasHorizontal)
                    {
                        g.SmoothingMode = SmoothingMode.None;
                        using (var background = new SolidBrush(owner.BackColor)) g.FillRectangle(background, new Rectangle(vertical.Left, horizontal.Top, vertical.Width, horizontal.Height));
                    }
                }
            }
            finally { painting = false; }
        }
        protected override void WndProc(ref Message message)
        {
            int id = message.Msg;
            // Native scrollbar dragging runs a modal message loop. A short-lived timer
            // repaints its intermediate states without replacing native input handling.
            if (id == 0xA0 || id == 0xA1 || id == 0x20A || id == 0x20E)
            { activeUntil = unchecked(Environment.TickCount + 600); pulse.Start(); }
            base.WndProc(ref message);
            if (disposed || Handle == IntPtr.Zero) return;
            if (id == 0x317 && (message.LParam.ToInt64() & 2) != 0) PaintDC(message.WParam);
            else if (id == 0xF || id == 0x85 || id == 5 || id == 0xA0 || id == 0xA1 || id == 0xA2 || id == 0x115 || id == 0x114 || id == 0x20A || id == 0x20E || id == 0x100 || id == 0x102 || id == 0xC || id == 0xB7 || id == 0x197) PaintWindow();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; pulse.Dispose();
            owner.HandleCreated -= Created; owner.HandleDestroyed -= Destroyed; owner.Disposed -= Disposed;
            owner.BackColorChanged -= Repaint; owner.VisibleChanged -= Repaint;
            if (Handle != IntPtr.Zero) ReleaseHandle();
        }
    }

    internal sealed class FlowButton : Button
    {
        protected override bool ShowFocusCues { get { return false; } }
        // Primary: accented action. Secondary: tonal surface. Quiet: text action.
        // Every role keeps its label visible; only hover/press/focus changes the surface.
        internal bool Primary, Quiet, Caption, Danger, Outline, AccentOutline, Strong, DragHint;
        internal Color Surface = Color.Empty;
        private bool hover, pressed;
        internal FlowButton(string text)
        {
            Text = text; Font = FlowTheme.Font(10); Cursor = Cursors.Hand; Height = FlowTheme.P(38);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; ForeColor = FlowTheme.Ink;
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = Enabled && e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { pressed = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled) hover = pressed = false; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (Enabled && e.KeyCode == Keys.Space) { pressed = true; Invalidate(); } base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { pressed = false; Invalidate(); base.OnKeyUp(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { /* Painted with the foreground to avoid flashing. */ }
        private void PaintSurface(PaintEventArgs e)
        {
            if (!Surface.IsEmpty) e.Graphics.Clear(Surface);
            else if (Parent == null || Parent.IsDisposed || Parent.Disposing) e.Graphics.Clear(FlowTheme.Background);
            else
            {
                // ButtonBase's themed background can fill transparent buttons. Repaint
                // the parent's actual surface so text actions blend into gradient cards.
                e.Graphics.Clear(Parent.BackColor);
                GraphicsState state = e.Graphics.Save();
                try
                {
                    e.Graphics.TranslateTransform(-Left, -Top);
                    using (var background = new PaintEventArgs(e.Graphics, Bounds))
                    { InvokePaintBackground(Parent, background); InvokePaint(Parent, background); }
                }
                finally { e.Graphics.Restore(state); }
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            PaintSurface(e);
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (GraphicsPath path = FlowTheme.Round(rect, FlowTheme.P(6)))
            {
                Color surface = !Surface.IsEmpty ? Surface : Parent == null ? FlowTheme.Background : Parent.BackColor;
                Color fill = Primary ? (hover ? FlowTheme.PrimaryHover : FlowTheme.Primary) : hover || Strong ? FlowTheme.Hover : FlowTheme.Panel;
                if (Danger && hover) fill = FlowTheme.Blend(FlowTheme.Danger, surface, .12);
                if (pressed) fill = Primary ? FlowTheme.Blend(Color.Black, FlowTheme.Primary, .15) : Danger ? FlowTheme.Blend(FlowTheme.Danger, surface, .20) : FlowTheme.Input;
                if (!Enabled) fill = FlowTheme.Blend(fill, surface, .45);
                if (Primary || !Quiet || Strong || Enabled && (hover || pressed))
                    using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (Outline || AccentOutline || Strong || Primary || !Quiet || Enabled && Focused && !Caption)
                {
                    Color border = Enabled && Focused && !Caption ? FlowTheme.Gold : AccentOutline ? FlowTheme.Blend(FlowTheme.Gold, surface, .35) : Strong ? FlowTheme.Teal : FlowTheme.Border;
                    if (hover && (!Focused || Danger)) border = Danger ? FlowTheme.Danger : AccentOutline ? FlowTheme.Gold : FlowTheme.HoverBorder;
                    if (!Enabled) border = FlowTheme.Blend(border, surface, .45);
                    using (var pen = new Pen(border, Enabled && Focused && !Caption ? 2 : 1))
                    { g.DrawPath(pen, path); }
                }
            }
            if (Caption)
            {
                float x = Width / 2f, y = Height / 2f, r = FlowTheme.P(5);
                using (Pen pen = new Pen(Enabled ? FlowTheme.Ink : FlowTheme.Muted, Math.Max(1, FlowTheme.Scale)))
                {
                    if (Text == "—") g.DrawLine(pen, x - r, y, x + r, y);
                    else if (Text == "□") g.DrawRectangle(pen, x - r, y - r, r * 2, r * 2);
                    else { g.DrawLine(pen, x - r, y - r, x + r, y + r); g.DrawLine(pen, x + r, y - r, x - r, y + r); }
                }
            }
            else FlowTheme.Text(g, Text, Font, !Enabled ? FlowTheme.DisabledInk : Primary ? FlowTheme.PrimaryInk : Strong ? FlowTheme.GoldLight : Danger ? hover ? FlowTheme.Danger : FlowTheme.Secondary : AccentOutline ? FlowTheme.GoldLight : ForeColor, ClientRectangle, ContentAlignment.MiddleCenter);
        }
    }

    internal sealed class FlowCheckBox : CheckBox
    {
        internal FlowCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Font = FlowTheme.Font(10); ForeColor = FlowTheme.Ink; Cursor = Cursors.Hand;
        }
        public override Size GetPreferredSize(Size proposedSize)
        {
            Size text = TextRenderer.MeasureText(Text, Font);
            return new Size(text.Width + FlowTheme.P(30), Math.Max(FlowTheme.P(24), text.Height + FlowTheme.P(6)));
        }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(Parent == null ? FlowTheme.Background : Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
            int side = FlowTheme.P(16), top = Math.Max(1, (Height - side) / 2);
            using (var path = FlowTheme.Round(new RectangleF(1, top, side, side), FlowTheme.P(3)))
            using (var fill = new SolidBrush(Checked && Enabled ? FlowTheme.Gold : FlowTheme.Input))
            using (var pen = new Pen(Enabled && (Checked || Focused) ? FlowTheme.Gold : FlowTheme.InputBorder, Focused ? 2 : 1))
            { g.FillPath(fill, path); g.DrawPath(pen, path); }
            if (Checked)
                using (var pen = new Pen(Enabled ? FlowTheme.Background : FlowTheme.Muted, FlowTheme.P(2)))
                    g.DrawLines(pen, new[] { new Point(FlowTheme.P(4), top + FlowTheme.P(8)), new Point(FlowTheme.P(7), top + FlowTheme.P(11)), new Point(FlowTheme.P(13), top + FlowTheme.P(4)) });
            FlowTheme.Text(g, Text, Font, Enabled ? ForeColor : FlowTheme.Muted, new Rectangle(FlowTheme.P(26), 0, Math.Max(1, Width - FlowTheme.P(26)), Height), ContentAlignment.MiddleLeft);
        }
    }

    // Buffer page containers as well as the root form so hidden controls do not expose a blank surface.
    internal sealed class FlowPageHost : Panel
    {
        internal FlowPageHost() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
    }

    internal sealed class FlowCard : Panel
    {
        internal string Title = "", Detail = "";
        internal bool Parchment, Sidebar;
        internal bool HeaderDivider = true;
        internal bool ProgressHeader, FooterTools;
        internal bool CountBadge = false;
        private readonly Timer progressTimer = new Timer { Interval = 15 };
        private double progress, targetProgress, startProgress;
        private int progressStart;
        private bool disposingCard;
        internal double DisplayedProgress { get { return progress; } }
        internal FlowCard()
        {
            BackColor = FlowTheme.Panel;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            progressTimer.Tick += delegate
            {
                if (disposingCard) return;
                double elapsed = Math.Min(1, Math.Max(0, unchecked(Environment.TickCount - progressStart) / 220d));
                progress = startProgress + (targetProgress - startProgress) * (elapsed * elapsed * (3 - 2 * elapsed));
                if (elapsed >= 1 || !Visible) { progress = targetProgress; progressTimer.Stop(); }
                Invalidate();
            };
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        { e.Graphics.Clear(Parent == null ? FlowTheme.Background : Parent.BackColor); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (disposingCard) return;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Sidebar)
            {
                g.Clear(FlowTheme.Sidebar);
                using (var font = FlowTheme.Font(8.5f)) FlowTheme.Text(g, Title, font, FlowTheme.Muted, new Rectangle(FlowTheme.P(21), FlowTheme.P(53), Width - FlowTheme.P(42), FlowTheme.P(26)), ContentAlignment.MiddleLeft);
                base.OnPaint(e); return;
            }
            RectangleF rect = new RectangleF(0, 0, Width - 1f, Height - 1f);
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath path = FlowTheme.Round(rect, FlowTheme.P(10)))
            using (var brush = new SolidBrush(FlowTheme.Panel))
            using (Pen border = new Pen(FlowTheme.Border))
            {
                g.FillPath(brush, path); g.DrawPath(border, path);
            }
            int pad = FlowTheme.P(22), header = FlowTheme.P(58);
            if (Title.Length > 0)
            {
                string title = Title, count = "";
                if (ProgressHeader)
                {
                    var match = System.Text.RegularExpressions.Regex.Match(Title, @"^(.*?) · (\d+)/(\d+)$");
                    double next = 0;
                    if (match.Success)
                    {
                        title = match.Groups[1].Value; int filled = int.Parse(match.Groups[2].Value), total = int.Parse(match.Groups[3].Value);
                        count = filled.ToString().PadLeft(match.Groups[3].Value.Length) + "/" + total;
                        next = total == 0 ? 0 : Math.Max(0, Math.Min(1, filled / (double)total));
                    }
                    if (Math.Abs(next - targetProgress) > .0001)
                    { startProgress = progress; targetProgress = next; progressStart = Environment.TickCount; progressTimer.Start(); }
                }
                using (Font font = FlowTheme.Font(CountBadge ? 12 : 11.5f, FontStyle.Bold))
                {
                    FlowTheme.Text(g, title, font, FlowTheme.Ink, new Rectangle(pad, 0, Width - pad * 2, header), ContentAlignment.MiddleLeft);
                    if (count.Length > 0)
                    {
                        int titleWidth = TextRenderer.MeasureText(title, font).Width;
                        using (var digits = FlowTheme.Mono(9.5f))
                            FlowTheme.Badge(g, count, new Rectangle(pad + titleWidth + FlowTheme.P(10), FlowTheme.P(17), Math.Max(FlowTheme.P(50), TextRenderer.MeasureText(count, digits).Width + FlowTheme.P(14)), FlowTheme.P(25)));
                    }
                }
                if (CountBadge) FlowTheme.Badge(g, Detail, new Rectangle(Width - pad - FlowTheme.P(46), FlowTheme.P(17), FlowTheme.P(46), FlowTheme.P(25)));
                else using (Font font = FlowTheme.Font(9))
                    FlowTheme.Text(g, Detail, font, FlowTheme.Secondary, new Rectangle(Width - FlowTheme.P(180), 0, FlowTheme.P(156), header), ContentAlignment.MiddleRight);
                if (HeaderDivider) using (Pen pen = new Pen(FlowTheme.Divider)) g.DrawLine(pen, pad, header, Width - pad, header);
                if (ProgressHeader)
                {
                    var smoothing = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
                    using (var track = new SolidBrush(FlowTheme.Divider)) g.FillRectangle(track, pad, header, Width - pad * 2, FlowTheme.P(2));
                    if (progress > 0) using (var fill = new SolidBrush(FlowTheme.Gold)) g.FillRectangle(fill, pad, header, (float)((Width - pad * 2) * progress), FlowTheme.P(2));
                    g.SmoothingMode = smoothing;
                }
            }
            if (FooterTools) using (var line = new Pen(FlowTheme.Divider)) g.DrawLine(line, FlowTheme.P(12), Height - FlowTheme.P(66), Width - FlowTheme.P(12), Height - FlowTheme.P(66));
            if (Parchment)
            {
                RectangleF paper = new RectangleF(pad, header + FlowTheme.P(15), Math.Max(1, Width - 2 * pad - 1), Math.Max(1, Height - header - FlowTheme.P(35) - 1));
                using (GraphicsPath path = FlowTheme.Round(paper, FlowTheme.P(7)))
                using (var fill = new SolidBrush(FlowTheme.Preview))
                using (Pen border = new Pen(FlowTheme.Border))
                {
                    g.FillPath(fill, path); g.DrawPath(border, path);
                }
            }
            base.OnPaint(e);
        }
        protected override void Dispose(bool disposing) { if (disposing) { disposingCard = true; progressTimer.Dispose(); } base.Dispose(disposing); }
    }

    internal sealed class FlowFieldLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            RectangleF area = new RectangleF(2, 0, Math.Max(1, Width - 4), Height);
            using (var format = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = TextAlign == ContentAlignment.MiddleLeft ? StringAlignment.Center : StringAlignment.Near, Trimming = StringTrimming.None })
            using (var ink = new SolidBrush(FlowTheme.Secondary))
            {
                e.Graphics.DrawString(Text, Font, ink, area, format);
                if (Text.EndsWith("（选填）", StringComparison.Ordinal))
                {
                    format.SetMeasurableCharacterRanges(new[] { new CharacterRange(Text.Length - 4, 4) });
                    var regions = e.Graphics.MeasureCharacterRanges(Text, Font, area, format);
                    foreach (var region in regions)
                        using (region)
                        {
                            GraphicsState state = e.Graphics.Save(); e.Graphics.SetClip(region, CombineMode.Intersect);
                            using (var muted = new SolidBrush(FlowTheme.Muted)) e.Graphics.DrawString(Text, Font, muted, area, format);
                            e.Graphics.Restore(state);
                        }
                }
            }
        }
    }

    internal sealed class FlowInput : Panel
    {
        internal readonly TextBox Editor;
        internal bool Search;
        internal bool Expandable = true;
        internal Padding EditorPadding = new Padding(FlowTheme.P(12), FlowTheme.P(10), FlowTheme.P(12), FlowTheme.P(10));
        private bool focused;
        private bool hover;
        private bool expanding;
        private readonly FlowButton expand;
        internal FlowInput(TextBox editor)
        {
            Editor = editor; BackColor = FlowTheme.Panel;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            editor.BorderStyle = BorderStyle.None; editor.BackColor = FlowTheme.Input; editor.ForeColor = FlowTheme.Ink;
            editor.Font = FlowTheme.Font(10); editor.Margin = Padding.Empty;
            editor.GotFocus += delegate { focused = true; Invalidate(); };
            editor.LostFocus += delegate { focused = false; Invalidate(); };
            editor.MouseEnter += delegate { hover = true; Invalidate(); };
            editor.MouseLeave += delegate { hover = ClientRectangle.Contains(PointToClient(Cursor.Position)); Invalidate(); };
            editor.EnabledChanged += delegate { editor.BackColor = editor.Enabled ? FlowTheme.Input : FlowTheme.DisabledInput; editor.ForeColor = editor.Enabled ? FlowTheme.Ink : FlowTheme.DisabledInk; Invalidate(); };
            FlowTheme.Dark(editor); Controls.Add(editor);
            expand = new FlowButton("↗") { Quiet = true, Surface = FlowTheme.Input, AccessibleName = "展开编辑", TabStop = true, TabIndex = 1, Cursor = Cursors.Hand };
            expand.Click += delegate { ExpandEditor(); };
            Controls.Add(expand);
            editor.MultilineChanged += delegate { PerformLayout(); };
            editor.ReadOnlyChanged += delegate { PerformLayout(); };
            editor.EnabledChanged += delegate { expand.Enabled = editor.Enabled; };
            editor.KeyDown += delegate(object sender, KeyEventArgs e) { if (editor.Multiline && e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ExpandEditor(); } };
            PerformLayout();
        }
        private void ExpandEditor()
        {
            if (expanding || !Editor.Enabled || Editor.ReadOnly || !Editor.Multiline) return;
            expanding=true;
            string name=string.IsNullOrWhiteSpace(Editor.AccessibleName)?"输入内容":Editor.AccessibleName;
            var dialog=new PreviewEditor(Editor.Text,Editor.SelectionStart,"FlowLaunch · 启流 · 编辑"+name,"修改后点击完成回填输入框。Ctrl+Enter 完成 · Esc 取消");
            dialog.ConfigureInput(Editor.WordWrap,Editor.MaxLength);
            try { InlinePages.Show(this,dialog,result=>{
                expanding=false;
                if(result==DialogResult.OK && !Editor.IsDisposed)Editor.Text=dialog.EditedText;
            }); } catch {expanding=false;dialog.Dispose();throw;}
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int p = EditorPadding.Right, left = Search ? FlowTheme.P(40) : EditorPadding.Left;
            bool canExpand = Expandable && expand != null && Editor.Multiline && !Editor.ReadOnly;
            int extra = canExpand ? FlowTheme.P(32) : 0;
            Editor.Bounds = new Rectangle(left, Editor.Multiline ? EditorPadding.Top : Math.Max(1, (Height - Editor.PreferredHeight) / 2), Math.Max(1, Width - left - p - extra), Editor.Multiline ? Math.Max(1, Height - EditorPadding.Vertical) : Editor.PreferredHeight);
            if (expand != null) { expand.Visible = canExpand; expand.Enabled = Editor.Enabled; expand.Bounds = new Rectangle(Math.Max(0, Width - FlowTheme.P(34)), FlowTheme.P(3), FlowTheme.P(29), FlowTheme.P(27)); expand.BringToFront(); }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = FlowTheme.Round(new RectangleF(1, 1, Width - 3f, Height - 3f), FlowTheme.P(7)))
            using (SolidBrush fill = new SolidBrush(Editor.Enabled ? FlowTheme.Input : FlowTheme.DisabledInput))
            using (Pen border = new Pen(!Editor.Enabled ? FlowTheme.Blend(FlowTheme.InputBorder, FlowTheme.Panel, .45) : focused ? FlowTheme.Gold : hover ? FlowTheme.HoverBorder : FlowTheme.InputBorder))
            {
                e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(border, path);
                if (focused && Editor.Enabled)
                {
                    using (var glow = new Pen(FlowTheme.Blend(FlowTheme.Gold, FlowTheme.Input, .14), FlowTheme.P(4))) e.Graphics.DrawPath(glow, path);
                    using (var focus = new Pen(FlowTheme.Gold)) e.Graphics.DrawPath(focus, path);
                }
            }
            if (Search)
                using (Pen icon = new Pen(FlowTheme.Muted, FlowTheme.P(1)))
                {
                    float y = Height / 2f - FlowTheme.P(7);
                    e.Graphics.DrawEllipse(icon, FlowTheme.P(14), y, FlowTheme.P(12), FlowTheme.P(12));
                    e.Graphics.DrawLine(icon, FlowTheme.P(24), y + FlowTheme.P(10), FlowTheme.P(29), y + FlowTheme.P(15));
                }
        }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool blocked = !Editor.Enabled;
            foreach (Control child in Controls) if (child is FlowSelect && !child.Enabled && child.Bounds.Contains(e.Location)) blocked = true;
            Cursor = blocked ? Cursors.No : Cursors.Default; base.OnMouseMove(e);
        }
    }

    // One themed, non-editable selector for template variables and settings.
    // Its popup owns only this selector's options; dependencies are explicit template metadata.
    internal sealed class FlowSelect : Control
    {
        internal bool WhiteWhenDisabled;
        private readonly ListBox choices;
        private readonly ToolStripControlHost host;
        private readonly SelectPopup popup;
        private int selectedIndex = -1;
        private bool hover;
        private string typed = "";
        private DateTime lastTyped;
        internal string Placeholder = "请选择";
        internal event EventHandler SelectedIndexChanged;
        internal ListBox.ObjectCollection Items { get { return choices.Items; } }
        internal void ReplaceItems(string[] items, string value)
        {
            if (DroppedDown) popup.Close();
            string previous = Text;
            choices.BeginUpdate();
            try
            {
                selectedIndex = -1; choices.Items.Clear(); choices.Items.AddRange(items);
                selectedIndex = value == null ? -1 : choices.Items.IndexOf(value);
                base.Text = selectedIndex < 0 ? "" : choices.Items[selectedIndex].ToString();
            }
            finally { choices.EndUpdate(); }
            Invalidate();
            if (previous != Text)
            {
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }
        internal int SelectedIndex
        {
            get { return selectedIndex; }
            set
            {
                if (value < -1 || value >= Items.Count) throw new ArgumentOutOfRangeException("value");
                if (selectedIndex == value) return;
                selectedIndex = value; base.Text = value < 0 ? "" : Items[value].ToString();
                Invalidate(); choices.Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }
        internal object SelectedItem { get { return selectedIndex < 0 ? null : Items[selectedIndex]; } }
        internal bool DroppedDown { get { return popup.Visible; } set { if (value) Open(); else popup.Close(); } }
        public override string Text
        {
            get { return base.Text; }
            set { if (choices == null) base.Text = value; else SelectedIndex = Items.IndexOf(value); }
        }
        internal FlowSelect()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = FlowTheme.Input; ForeColor = FlowTheme.Ink; Font = FlowTheme.Font(10);
            Cursor = Cursors.Hand; TabStop = true; AccessibleRole = AccessibleRole.ComboBox;
            Size = new Size(FlowTheme.P(180), FlowTheme.P(38));
            choices = new ListBox { BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed,
                BackColor = FlowTheme.Input, ForeColor = FlowTheme.Ink, Font = Font, ItemHeight = FlowTheme.P(34) };
            FlowTheme.Dark(choices);
            choices.DrawItem += DrawChoice;
            choices.MouseMove += delegate(object sender, MouseEventArgs e) { int index = choices.IndexFromPoint(e.Location); if (index >= 0) choices.SelectedIndex = index; };
            choices.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left && choices.IndexFromPoint(e.Location) >= 0) Commit(); };
            choices.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Commit(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape || (e.Alt && e.KeyCode == Keys.Up)) { popup.Close(); Focus(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Tab) { popup.Close(); Focus(); if (Parent != null) Parent.SelectNextControl(this, !e.Shift, true, true, true); e.SuppressKeyPress = true; }
            };
            host = new ToolStripControlHost(choices) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty };
            popup = new SelectPopup { AutoSize = false, Padding = new Padding(FlowTheme.P(5)), Margin = Padding.Empty, DropShadowEnabled = true };
            popup.Items.Add(host);
            popup.Closed += delegate { Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); };
        }
        private void Open()
        {
            if (!Enabled || Items.Count == 0 || popup.Visible) return;
            Focus(); choices.Font = Font; choices.AccessibleName = AccessibleName;
            choices.ItemHeight = Math.Max(FlowTheme.P(34), Font.Height + FlowTheme.P(12));
            int pad = popup.Padding.Horizontal;
            int width = Width;
            foreach (object item in Items) width = Math.Max(width, TextRenderer.MeasureText(item.ToString(), Font).Width + FlowTheme.P(54));
            width = Math.Min(width, Screen.FromControl(this).WorkingArea.Width);
            int height = Math.Min(8, Items.Count) * choices.ItemHeight;
            host.Size = choices.Size = new Size(Math.Max(1, width - pad), height);
            popup.Size = new Size(width, height + popup.Padding.Vertical);
            choices.SelectedIndex = SelectedIndex >= 0 ? SelectedIndex : 0;
            if (choices.SelectedIndex >= 0) choices.TopIndex = choices.SelectedIndex;
            Point point = PointToScreen(new Point(0, Height + FlowTheme.P(4)));
            Rectangle screen = Screen.FromControl(this).WorkingArea;
            point.X = Math.Max(screen.Left, Math.Min(point.X, screen.Right - popup.Width));
            if (point.Y + popup.Height > screen.Bottom) point.Y = Math.Max(screen.Top, PointToScreen(Point.Empty).Y - popup.Height - FlowTheme.P(4));
            popup.Show(point); choices.Focus(); Invalidate();
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
        }
        private void Commit() { if (choices.SelectedIndex >= 0) SelectedIndex = choices.SelectedIndex; popup.Close(); Focus(); }
        private void DrawChoice(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush fill = new SolidBrush(FlowTheme.Input)) e.Graphics.FillRectangle(fill, e.Bounds);
            Rectangle bounds = e.Bounds; bounds.Inflate(-FlowTheme.P(2), -FlowTheme.P(2));
            if ((e.State & DrawItemState.Selected) != 0)
                using (GraphicsPath path = FlowTheme.Round(bounds, FlowTheme.P(4)))
                using (SolidBrush fill = new SolidBrush(FlowTheme.Hover)) e.Graphics.FillPath(fill, path);
            Rectangle text = bounds; text.X += FlowTheme.P(11); text.Width -= FlowTheme.P(42);
                FlowTheme.Text(e.Graphics, Items[e.Index].ToString().Length == 0 ? "留空（不指定）" : Items[e.Index].ToString(), Font, FlowTheme.Ink, text, ContentAlignment.MiddleLeft);
            if (e.Index == SelectedIndex)
                FlowTheme.Text(e.Graphics, "✓", Font, FlowTheme.Gold, new Rectangle(bounds.Right - FlowTheme.P(30), bounds.Top, FlowTheme.P(25), bounds.Height), ContentAlignment.MiddleCenter);
        }
        protected override bool IsInputKey(Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || key == Keys.Home || key == Keys.End || key == Keys.Space || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F4 || e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || (e.Alt && e.KeyCode == Keys.Down)) { DroppedDown = !DroppedDown; e.Handled = e.SuppressKeyPress = true; }
            else if (Items.Count > 0 && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down || e.KeyCode == Keys.Home || e.KeyCode == Keys.End))
            {
                SelectedIndex = e.KeyCode == Keys.Home ? 0 : e.KeyCode == Keys.End ? Items.Count - 1 : Math.Max(0, Math.Min(Items.Count - 1, SelectedIndex + (e.KeyCode == Keys.Up ? -1 : 1)));
                e.Handled = e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar))
            {
                typed = (DateTime.UtcNow - lastTyped).TotalSeconds < 1 ? typed + e.KeyChar : e.KeyChar.ToString(); lastTyped = DateTime.UtcNow;
                int found = choices.FindString(typed); if (found >= 0) SelectedIndex = found; e.Handled = true;
            }
            base.OnKeyPress(e);
        }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) DroppedDown = !DroppedDown; }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { if (!Enabled && popup != null) popup.Close(); Invalidate(); base.OnEnabledChanged(e); }
        protected override AccessibleObject CreateAccessibilityInstance() { return new SelectAccessibility(this); }
        private sealed class SelectAccessibility : ControlAccessibleObject
        {
            private readonly FlowSelect select;
            internal SelectAccessibility(FlowSelect select) : base(select) { this.select = select; }
            public override AccessibleRole Role { get { return AccessibleRole.ComboBox; } }
            public override string Value { get { return select.Text; } set { select.Text = value; } }
            public override string DefaultAction { get { return select.DroppedDown ? "收起" : "展开"; } }
            public override AccessibleStates State { get { return base.State | AccessibleStates.ReadOnly | AccessibleStates.HasPopup | (select.DroppedDown ? AccessibleStates.Expanded : AccessibleStates.Collapsed); } }
            public override void DoDefaultAction() { select.DroppedDown = !select.DroppedDown; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent == null ? FlowTheme.Panel : Parent.BackColor);
            Cursor = Enabled ? Cursors.Hand : Cursors.No;
            RectangleF rect = new RectangleF(1, 1, Math.Max(1, Width - 3f), Math.Max(1, Height - 3f));
            using (GraphicsPath path = FlowTheme.Round(rect, FlowTheme.P(7)))
            using (SolidBrush fill = new SolidBrush(Enabled || WhiteWhenDisabled ? FlowTheme.Input : FlowTheme.DisabledInput))
            using (Pen pen = new Pen(!Enabled ? FlowTheme.Blend(FlowTheme.InputBorder, FlowTheme.Panel, .45) : Focused || DroppedDown ? FlowTheme.Gold : hover ? FlowTheme.HoverBorder : FlowTheme.InputBorder))
            {
                g.FillPath(fill, path);
                if (Enabled && (Focused || DroppedDown)) using (var glow = new Pen(FlowTheme.Blend(FlowTheme.Gold, FlowTheme.Input, .14), FlowTheme.P(4))) g.DrawPath(glow, path);
                g.DrawPath(pen, path);
            }
            FlowTheme.Text(g, SelectedIndex < 0 ? Placeholder : Text.Length == 0 ? "留空（不指定）" : Text, Font, !Enabled ? FlowTheme.DisabledInk : SelectedIndex >= 0 ? ForeColor : FlowTheme.Muted,
                new Rectangle(FlowTheme.P(12), 0, Math.Max(1, Width - FlowTheme.P(48)), Height), ContentAlignment.MiddleLeft);
            float x = Width - FlowTheme.P(21), y = Height / 2f, d = FlowTheme.P(4), direction = DroppedDown ? -1 : 1;
            using (Pen pen = new Pen(Enabled ? FlowTheme.Secondary : FlowTheme.DisabledInk, Math.Max(1.3f, FlowTheme.Scale)))
                g.DrawLines(pen, new[] { new PointF(x - d, y - direction * d / 2), new PointF(x, y + direction * d / 2), new PointF(x + d, y - direction * d / 2) });
        }
        protected override void Dispose(bool disposing) { if (disposing && popup != null) popup.Dispose(); base.Dispose(disposing); }
        private sealed class SelectPopup : ToolStripDropDown
        {
            internal SelectPopup() { BackColor = FlowTheme.Input; }
            protected override void OnPaintBackground(PaintEventArgs e)
            {
                e.Graphics.Clear(FlowTheme.Input); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = FlowTheme.Round(new RectangleF(0, 0, Width - 1f, Height - 1f), FlowTheme.P(6)))
                using (Pen pen = new Pen(FlowTheme.HoverBorder)) e.Graphics.DrawPath(pen, path);
            }
            protected override void OnPaint(PaintEventArgs e) { }
        }
    }

    internal sealed class FlowTemplateList : ListBox
    {
        protected override bool ShowFocusCues { get { return false; } }
        internal bool Tabs, Workflows;
        internal FlowTemplateList()
        {
            DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = FlowTheme.P(48);
            BorderStyle = BorderStyle.None; BackColor = FlowTheme.Panel; ForeColor = FlowTheme.Ink;
            Font = FlowTheme.Font(10.5f); IntegralHeight = false; FlowTheme.Dark(this);
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush background = new SolidBrush(BackColor)) g.FillRectangle(background, e.Bounds);
            bool selected = (e.State & DrawItemState.Selected) != 0;
            Rectangle bounds = e.Bounds; bounds.Inflate(-FlowTheme.P(3), -FlowTheme.P(3));
            if (selected)
            {
                using (GraphicsPath path = FlowTheme.Round(bounds, FlowTheme.P(5)))
                using (var fill = new SolidBrush(Tabs ? Color.FromArgb(255,240,228) : FlowTheme.Hover)) g.FillPath(fill, path);
                using (SolidBrush marker = new SolidBrush(FlowTheme.Primary)) { if(Tabs)g.FillRectangle(marker,bounds.Left,bounds.Bottom-FlowTheme.P(2),bounds.Width,FlowTheme.P(2));else g.FillRectangle(marker,bounds.Left,bounds.Top+FlowTheme.P(5),FlowTheme.P(3),bounds.Height-FlowTheme.P(10)); }
            }
            PromptTemplate template = Items[e.Index] as PromptTemplate;
            var workflow=Items[e.Index] as PromptWorkflows.WorkflowDefinition;
            string text = template != null ? template.Name : workflow != null ? workflow.name : Items[e.Index].ToString();
            if (text.StartsWith("令匣 · ", StringComparison.Ordinal))
            {
                string shortName = text.Substring(5);
                bool duplicate = false;
                foreach (object item in Items) { PromptTemplate other = item as PromptTemplate; if (other != null && other != template && other.Name == shortName) duplicate = true; }
                if (!duplicate) text = shortName;
            }
            Rectangle textBounds = bounds; textBounds.Inflate(-FlowTheme.P(15), 0);
            if(Workflows) {
                float x=bounds.Left+FlowTheme.P(14),y=bounds.Top+(bounds.Height-FlowTheme.P(15))/2f;
                using(var pen=new Pen(selected?FlowTheme.Teal:FlowTheme.Secondary,1f)) {
                    g.DrawRectangle(pen,x,y,FlowTheme.P(11),FlowTheme.P(15));
                    g.DrawLine(pen,x+FlowTheme.P(3),y+FlowTheme.P(5),x+FlowTheme.P(8),y+FlowTheme.P(5));
                    g.DrawLine(pen,x+FlowTheme.P(3),y+FlowTheme.P(9),x+FlowTheme.P(8),y+FlowTheme.P(9));
                }
                textBounds.X+=FlowTheme.P(24);textBounds.Width-=FlowTheme.P(24);
            }
            FlowTheme.Text(g, text, Font, selected ? FlowTheme.GoldLight : FlowTheme.Ink, textBounds, ContentAlignment.MiddleLeft);

        }
    }
}
