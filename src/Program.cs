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

namespace FlowLaunch
{
    internal sealed class DockSphere : Form
    {
        private readonly Image brandMark;
        private readonly string positionFile;
        private readonly ToolTip toolTip;

        private static readonly int Pad = FlowTheme.P(4);
        private static readonly int BodySize = FlowTheme.P(FlowTheme.CrestDiameter);

        private Point startLocation;
        private readonly SphereGesture gesture = new SphereGesture();
        private bool hovering;
        private readonly System.Windows.Forms.Timer holdTimer;

        internal ContextMenuStrip DockMenu { get; set; }
        internal event EventHandler OpenRequested;
        internal event EventHandler WorkflowsRequested;

        [DllImport("user32.dll")] private static extern int GetMessageTime();

        internal DockSphere(Image brandMark, string positionFile)
        {
            this.brandMark = brandMark;
            this.positionFile = positionFile;
            holdTimer = new System.Windows.Forms.Timer { Interval = SphereGesture.HoldMilliseconds };
            holdTimer.Tick += delegate
            {
                holdTimer.Stop();
                if (!Capture || Control.MouseButtons != MouseButtons.Left || !gesture.TryHold(Cursor.Position, unchecked((uint)Environment.TickCount))) return;
                Capture = false;
                if (WorkflowsRequested != null) WorkflowsRequested(this, EventArgs.Empty);
            };
            Text = "FlowLaunch 悬浮球";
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
            toolTip.SetToolTip(this, "FlowLaunch · 单击或长按展开提示词 · 拖动移动 · 右键菜单");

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


        internal Bitmap RenderFrame()
        {
            if (IsDisposed) throw new ObjectDisposedException("DockSphere");
            var image = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(image))
            {
                g.Clear(Color.Transparent); g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var tile = new RectangleF(Pad, Pad, BodySize, BodySize);
                for (int i = 3; i >= 1; i--)
                    using (var path = FlowTheme.Round(new RectangleF(Pad-i+1, Pad-i+2, BodySize+i*2-2, BodySize+i*2-2), BodySize*.24f))
                    using (var shadow = new SolidBrush(Color.FromArgb(hovering ? 14 : 8, 23, 43, 58)))
                        g.FillPath(shadow, path);
                if (hovering) tile.Inflate(FlowTheme.P(1), FlowTheme.P(1));
                g.DrawImage(brandMark, tile);
            }
            return image;
        }

        private void UpdateSurface()
        {
            if (IsDisposed || !IsHandleCreated) return;
            using (var image = RenderFrame()) LayeredFrame.Present(this, image);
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
                brandMark.Dispose();
            }
            base.Dispose(disposing);
        }
    }

}
