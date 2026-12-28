using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal sealed class WorkflowWheel : Form
    {
        internal const int Diameter = 140, Center = 70, OuterRadius = 66, InnerRadius = 18;
        internal const float LabelRadius = 44;
        private const int PageSize = 8;
        internal event Action<string> Selected;
        internal event EventHandler OpenRequested;
        private readonly List<string> groups;
        private readonly Form sphere;
        private readonly Point original;
        private readonly Image crest;
        private readonly ToolTip toolTip = new ToolTip { InitialDelay = 450, ReshowDelay = 100, ShowAlways = true };
        private int page, hover = -1;
        private bool ready, restored;
        private bool pressed;
        private bool disposingWheel;
        internal int VisibleCount { get { return Math.Min(PageSize, groups.Count - page * PageSize); } }
        internal int CurrentPage { get { return page; } }

        internal WorkflowWheel(List<PromptTemplate> templates, Form sphere)
            : this(templates.SelectMany(t => t.Tags), sphere) { }
        internal WorkflowWheel(IEnumerable<string> names, Form sphere)
        {
            groups = names.Distinct().ToList();
            if (groups.Count == 0) throw new ArgumentException("没有可用的工作流。");
            crest = FlowTheme.LoadCrest();
            this.sphere = sphere; original = sphere.Location;
            Text = "FlowLaunch · 启流 · 工作流"; AccessibleName = "FlowLaunch workflow wheel";
            AccessibleDescription = "Select a workflow. Escape closes. Scroll or arrow keys change pages.";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; KeyPreview = true;
            ClientSize = new Size(FlowTheme.P(Diameter), FlowTheme.P(Diameter));
            Rectangle area = Screen.FromControl(sphere).WorkingArea;
            int x = sphere.Left + sphere.Width / 2, y = sphere.Top + sphere.Height / 2;
            x = Math.Max(area.Left + Width / 2, Math.Min(area.Right - Width / 2, x));
            y = Math.Max(area.Top + Height / 2, Math.Min(area.Bottom - Height / 2, y));
            Location = new Point(x - Width / 2, y - Height / 2);
            sphere.Location = new Point(x - sphere.Width / 2, y - sphere.Height / 2);
            sphere.Hide();
            Shown += delegate { ready = true; UpdateSurface(); Activate(); };
            Deactivate += delegate { if (ready) Close(); };
            FormClosed += delegate { RestoreSphere(); };
        }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80; return cp; }
        }
        internal static GraphicsPath Sector(int index, int count)
        {
            if (count < 1 || index < 0 || index >= count) throw new ArgumentOutOfRangeException("index");
            GraphicsPath path = new GraphicsPath(FillMode.Alternate);
            RectangleF outer = new RectangleF(Center - OuterRadius, Center - OuterRadius, OuterRadius * 2, OuterRadius * 2);
            RectangleF inner = new RectangleF(Center - InnerRadius, Center - InnerRadius, InnerRadius * 2, InnerRadius * 2);
            if (count == 1) { path.AddEllipse(outer); path.AddEllipse(inner); return path; }
            float sweep = 360f / count, start = -90 - sweep / 2 + index * sweep;
            path.AddArc(outer, start, sweep);
            path.AddArc(inner, start + sweep, -sweep);
            path.CloseFigure(); return path;
        }
        internal int HitTest(Point point)
        {
            PointF logical = new PointF(point.X * Diameter / (float)Width, point.Y * Diameter / (float)Height);
            for (int i = 0; i < VisibleCount; i++) using (GraphicsPath path = Sector(i, VisibleCount)) if (path.IsVisible(logical)) return i;
            return -1;
        }
        internal Bitmap RenderFrame()
        {
            if(disposingWheel || Disposing || IsDisposed)throw new ObjectDisposedException("WorkflowWheel");
            Bitmap bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                g.ScaleTransform(Width / (float)Diameter, Height / (float)Diameter);
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                RectangleF outer = new RectangleF(Center-OuterRadius, Center-OuterRadius, OuterRadius*2, OuterRadius*2);
                using (SolidBrush shadow = new SolidBrush(Color.FromArgb(16, 23, 43, 58))) g.FillEllipse(shadow, 3, 5, 134, 134);
                for (int i = 0; i < VisibleCount; i++)
                {
                    using (GraphicsPath path = Sector(i, VisibleCount))
                    using (var fill = new SolidBrush(i == hover ? FlowTheme.Hover : FlowTheme.Panel)) g.FillPath(fill, path);
                }
                using (Pen line = new Pen(FlowTheme.Border, .8f))
                {
                    if (VisibleCount > 1)
                        for (int i = 0; i < VisibleCount; i++)
                        {
                            double angle = (-90 - 180f / VisibleCount + i * 360f / VisibleCount) * Math.PI / 180;
                            g.DrawLine(line, Center + (float)Math.Cos(angle) * InnerRadius, Center + (float)Math.Sin(angle) * InnerRadius, Center + (float)Math.Cos(angle) * OuterRadius, Center + (float)Math.Sin(angle) * OuterRadius);
                        }
                }
                using (var centerFill = new SolidBrush(FlowTheme.Panel))
                    g.FillEllipse(centerFill, Center-InnerRadius, Center-InnerRadius, InnerRadius*2, InnerRadius*2);
                using (var edge = new Pen(FlowTheme.Border, 1f))
                {
                    g.DrawEllipse(edge, outer);
                    g.DrawEllipse(edge, Center-InnerRadius, Center-InnerRadius, InnerRadius*2, InnerRadius*2);
                }
                if (hover >= 0)
                    using (GraphicsPath path = Sector(hover, VisibleCount))
                    using (Pen light = new Pen(FlowTheme.Teal, 1.2f)) g.DrawPath(light, path);
                for (int i = 0; i < VisibleCount; i++)
                {
                    double angle = (-90 + i * 360f / VisibleCount) * Math.PI / 180;
                    float x = Center + (float)Math.Cos(angle) * LabelRadius, y = Center + (float)Math.Sin(angle) * LabelRadius;
                    float tangent = VisibleCount <= 2 ? 68 : 2 * LabelRadius * (float)Math.Sin(Math.PI / VisibleCount) - 4;
                    float width = Math.Min(68, Math.Min(tangent, 2 * (OuterRadius - Math.Abs(x - Center)) - 10));
                    string name = groups[page * PageSize + i];
                    bool compactChinese = VisibleCount > 4 && name.Length >= 5 && name.Length <= 6 && name.All(c => c >= '\u4e00' && c <= '\u9fff');
                    if (VisibleCount > 4 && name.Length >= 4 && name.Length <= 6 && name.All(c => c >= '\u4e00' && c <= '\u9fff'))
                        name = name.Insert((name.Length + 1) / 2, "\n");
                    float size = compactChinese ? 8f : VisibleCount > 4 ? 9f : 11;
                    using (Font font = new Font("Microsoft YaHei UI", size, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (SolidBrush ink = new SolidBrush(i == hover ? FlowTheme.GoldLight : FlowTheme.Ink))
                    using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.LineLimit })
                        g.DrawString(name, font, ink, new RectangleF(x - width / 2, y - 16, width, 32), format);
                }
                float diameter = 28;
                FlowTheme.Crest(g, crest, new RectangleF(Center - diameter / 2, Center - diameter / 2, diameter, diameter));
            }
            return bitmap;
        }
        private void UpdateSurface()
        {
            if (!IsHandleCreated || disposingWheel || Disposing || IsDisposed) return;
            using (Bitmap image = RenderFrame()) LayeredFrame.Present(this, image);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int next = HitTest(e.Location);
            if (next != hover)
            {
                hover = next; Cursor = hover < 0 ? Cursors.Default : Cursors.Hand;
                toolTip.SetToolTip(this, hover < 0 ? "" : groups[page * PageSize + hover] + (groups.Count > PageSize ? " · Scroll to switch pages" : ""));
                UpdateSurface();
            }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hover = -1; UpdateSurface(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = e.Button == MouseButtons.Left; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { if (e.Button == MouseButtons.Right) Close(); base.OnMouseUp(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && pressed)
            {
                pressed = false;
                int index = HitTest(e.Location);
                float dx = e.X * Diameter / (float)Width - Center, dy = e.Y * Diameter / (float)Height - Center;
                if (index >= 0) Choose(index);
                else if (dx * dx + dy * dy <= InnerRadius * InnerRadius)
                {
                    Close(); if (OpenRequested != null) OpenRequested(this, EventArgs.Empty);
                }
                else Close();
            }
            base.OnMouseClick(e);
        }
        private void Choose(int index) { if (Selected != null) Selected(groups[page * PageSize + index]); }
        internal void TurnPage(int delta)
        {
            int total = (groups.Count + PageSize - 1) / PageSize;
            page = ((page + delta) % total + total) % total; hover = -1; toolTip.SetToolTip(this, ""); UpdateSurface();
        }
        protected override void OnMouseWheel(MouseEventArgs e) { TurnPage(e.Delta > 0 ? -1 : 1); base.OnMouseWheel(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            else if (e.KeyCode == Keys.Right) TurnPage(1);
            else if (e.KeyCode == Keys.Left) TurnPage(-1);
            else if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D8 && (int)e.KeyCode - (int)Keys.D1 < VisibleCount) Choose((int)e.KeyCode - (int)Keys.D1);
            base.OnKeyDown(e);
        }
        private void RestoreSphere()
        {
            if (restored || sphere == null || sphere.IsDisposed) return;
            restored = true; sphere.Location = original; sphere.Show();
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !disposingWheel) {
                disposingWheel=true;
                try {RestoreSphere();base.Dispose(true);}finally{toolTip.Dispose();crest.Dispose();}
            }else base.Dispose(disposing);
        }
    }

    internal static class LayeredFrame
    {
        [StructLayout(LayoutKind.Sequential)] private struct POINT { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { internal int Width, Height; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct BLEND { internal byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, ref POINT position, ref SIZE size, IntPtr memory, ref POINT source, int key, ref BLEND blend, int flags);
        internal static void Present(Form form, Bitmap image)
        {
            IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen), bitmap = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                bitmap = image.GetHbitmap(Color.FromArgb(0)); old = SelectObject(memory, bitmap);
                POINT destination = new POINT { X = form.Left, Y = form.Top }, source = new POINT();
                SIZE size = new SIZE { Width = image.Width, Height = image.Height };
                BLEND blend = new BLEND { Alpha = 255, Format = 1 };
                if (!UpdateLayeredWindow(form.Handle, screen, ref destination, ref size, memory, ref source, 0, ref blend, 2))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memory, old);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                DeleteDC(memory); ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }
}
