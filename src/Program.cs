using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace BrainResearchDock
{
    internal sealed class DockSphere : Form
    {
        private readonly Image fusionCrest;
        private readonly string positionFile;
        private readonly ToolTip toolTip;

        private const int Pad = 8;
        private const int BodySize = JanusTheme.CrestDiameter;

        private Point startLocation;
        private readonly SphereGesture gesture = new SphereGesture();
        private bool hovering;
        private readonly System.Windows.Forms.Timer holdTimer;

        internal ContextMenuStrip DockMenu { get; set; }
        internal event EventHandler OpenRequested;
        internal event EventHandler WorkflowsRequested;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr hObject);
        [DllImport("user32.dll")] private static extern int GetMessageTime();

        internal DockSphere(Image fusionCrest, string positionFile)
        {
            this.fusionCrest = fusionCrest;
            this.positionFile = positionFile;
            holdTimer = new System.Windows.Forms.Timer { Interval = SphereGesture.HoldMilliseconds };
            holdTimer.Tick += delegate
            {
                holdTimer.Stop();
                if (!Capture || Control.MouseButtons != MouseButtons.Left || !gesture.TryHold(Cursor.Position, unchecked((uint)Environment.TickCount))) return;
                Capture = false;
                if (WorkflowsRequested != null) WorkflowsRequested(this, EventArgs.Empty);
            };
            Text = "JANUS 悬浮球";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            Size = new Size(BodySize + Pad * 2, BodySize + Pad * 2);
            Cursor = Cursors.Hand;
            StartPosition = FormStartPosition.Manual;

            toolTip = new ToolTip
            {
                InitialDelay = 240,
                ReshowDelay = 120,
                AutoPopDelay = 3500,
                ShowAlways = true
            };
            toolTip.SetToolTip(this, "JANUS · 单击或长按展开提示词 · 拖动移动 · 右键菜单");

            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(area.Right - Width - 20, area.Top + (area.Height - Height) / 2);
            try
            {
                string[] values = File.ReadAllText(positionFile).Split(',');
                Point saved = new Point(int.Parse(values[0]), int.Parse(values[1]));
                if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(saved, Size))))
                {
                    Location = saved;
                }
            }
            catch (IOException) { }
            catch (FormatException) { }
            catch (IndexOutOfRangeException) { }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x8; // WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            UpdateSurface();
        }


        private void UpdateSurface()
        {
            if (IsDisposed || !IsHandleCreated) return;
            using (Bitmap bmp = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                // Soft ambient drop shadow
                for (int i = 5; i >= 1; i--)
                {
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(14, 10, 14, 22)))
                    {
                        g.FillEllipse(sb, Pad - i + 1f, Pad - i + 2.5f, BodySize + (i - 1) * 2f, BodySize + (i - 1) * 2f);
                    }
                }

                RectangleF sphereRect = new RectangleF(Pad, Pad, BodySize, BodySize);

                // Hover outer fusion halo (ember amber -> quench teal)
                if (hovering)
                {
                    using (LinearGradientBrush haloBrush = new LinearGradientBrush(
                        sphereRect,
                        Color.FromArgb(220, 245, 158, 11),
                        Color.FromArgb(220, 45, 212, 191),
                        45f))
                    using (Pen haloPen = new Pen(haloBrush, 3.2f))
                    {
                        g.DrawEllipse(haloPen, sphereRect.X - 2f, sphereRect.Y - 2f, sphereRect.Width + 4f, sphereRect.Height + 4f);
                    }
                }

                // Draw crisp fused emblem inside circular clip
                using (GraphicsPath clipPath = new GraphicsPath())
                {
                    clipPath.AddEllipse(sphereRect);
                    g.SetClip(clipPath);
                    g.DrawImage(fusionCrest, sphereRect);
                    g.ResetClip();
                }

                // Subtle brass specular rim
                using (Pen rimPen = new Pen(Color.FromArgb(hovering ? 255 : 210, 215, 190, 143), 1.4f))
                {
                    g.DrawEllipse(rimPen, sphereRect);
                }

                IntPtr screenDc = GetDC(IntPtr.Zero);
                IntPtr memDc = CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero;
                IntPtr oldBitmap = IntPtr.Zero;
                try
                {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBitmap = SelectObject(memDc, hBitmap);
                    SIZE size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                    POINT topPos = new POINT { x = Left, y = Top };
                    POINT srcPos = new POINT { x = 0, y = 0 };
                    BLENDFUNCTION blend = new BLENDFUNCTION
                    {
                        BlendOp = 0,
                        BlendFlags = 0,
                        SourceConstantAlpha = 255,
                        AlphaFormat = 1
                    };
                    UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref srcPos, 0, ref blend, 2);
                }
                finally
                {
                    if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                    if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                    DeleteDC(memDc);
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                startLocation = Location;
                gesture.Begin(PointToScreen(e.Location), unchecked((uint)GetMessageTime()));
                Capture = true;
                holdTimer.Start();
            }
            else if (e.Button == MouseButtons.Right) { gesture.Cancel(); holdTimer.Stop(); Capture = false; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (gesture.Tracking && Capture && e.Button == MouseButtons.Left)
            {
                Point cursor = PointToScreen(e.Location);
                gesture.Move(cursor);
                if (gesture.Dragging)
                {
                    holdTimer.Stop();
                    MoveSphere(cursor);
                }
            }
            else if (!hovering)
            {
                hovering = true;
                UpdateSurface();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (hovering)
            {
                hovering = false;
                UpdateSurface();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                holdTimer.Stop();
                Point cursor = PointToScreen(e.Location);
                var action = gesture.End(cursor, unchecked((uint)GetMessageTime()));
                Capture = false;
                if (action == SphereGestureAction.Drag)
                {
                    MoveSphere(cursor);
                    try { File.WriteAllText(positionFile, Left + "," + Top); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                else if (action == SphereGestureAction.Click && OpenRequested != null)
                {
                    OpenRequested(this, EventArgs.Empty);
                }
                else if (action == SphereGestureAction.Hold && WorkflowsRequested != null) WorkflowsRequested(this, EventArgs.Empty);
            }
            else if (e.Button == MouseButtons.Right && DockMenu != null)
            {
                DockMenu.Show(Cursor.Position);
            }
            base.OnMouseUp(e);
        }
        private void MoveSphere(Point cursor)
        {
            int dx = cursor.X - gesture.Start.X, dy = cursor.Y - gesture.Start.Y;
            Rectangle area = Screen.FromPoint(cursor).WorkingArea;
            Location = new Point(Math.Max(area.Left, Math.Min(area.Right - Width, startLocation.X + dx)),
                Math.Max(area.Top, Math.Min(area.Bottom - Height, startLocation.Y + dy)));
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture) { holdTimer.Stop(); if (gesture.Tracking) gesture.Cancel(); }
            base.OnMouseCaptureChanged(e);
        }
        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible && gesture != null) { gesture.Cancel(); if (holdTimer != null) holdTimer.Stop(); }
            base.OnVisibleChanged(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                toolTip.Dispose();
                holdTimer.Dispose();
                fusionCrest.Dispose();
            }
            base.Dispose(disposing);
        }
    }

}
