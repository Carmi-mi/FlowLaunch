using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrainResearchDock
{
    internal static class ScrollSurfaceTests
    {
        [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct Bar
        {
            internal int Size; internal Rect Bounds; internal int Arrow, Start, End, Reserved;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] internal uint[] State;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Range
        { internal int Size, Mask, Minimum, Maximum; internal uint Page; internal int Position, Track; }
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr handle, out Rect rect);
        [DllImport("user32.dll")] private static extern bool GetScrollBarInfo(IntPtr handle, int kind, ref Bar bar);
        [DllImport("user32.dll")] private static extern bool GetScrollInfo(IntPtr handle, int kind, ref Range range);
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wparam, IntPtr lparam);
        private static int checks;
        private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        private static Range Read(Control control, bool vertical)
        {
            var range = new Range { Size = Marshal.SizeOf(typeof(Range)), Mask = 0x17 };
            Check(GetScrollInfo(control.Handle, vertical ? 1 : 0, ref range), "Native scroll range remains available"); return range;
        }
        private static Bitmap Image(Control control)
        {
            var image = new Bitmap(control.Width, control.Height);
            using (var g = Graphics.FromImage(image))
            {
                IntPtr dc = g.GetHdc();
                try { SendMessage(control.Handle, 0x317, dc, new IntPtr(14)); }
                finally { g.ReleaseHdc(dc); }
            }
            return image;
        }
        private static void Surface(Control control, bool vertical, bool thumb, string path)
        {
            var bar = new Bar { Size = Marshal.SizeOf(typeof(Bar)), State = new uint[6] }; Rect window;
            Check(GetWindowRect(control.Handle, out window) && GetScrollBarInfo(control.Handle, vertical ? -5 : -6, ref bar), "Native scrollbar geometry is intact");
            var bounds = Rectangle.FromLTRB(bar.Bounds.Left - window.Left, bar.Bounds.Top - window.Top, bar.Bounds.Right - window.Left, bar.Bounds.Bottom - window.Top);
            using (var image = Image(control))
            {
                image.Save(path);
                int changed = 0, arrows = 0;
                for (int y = bounds.Top; y < bounds.Bottom; y++) for (int x = bounds.Left; x < bounds.Right; x++)
                {
                    if (image.GetPixel(x, y).ToArgb() == control.BackColor.ToArgb()) continue;
                    changed++;
                    int coordinate = vertical ? y - bounds.Top : x - bounds.Left;
                    if (coordinate < bar.Arrow || coordinate >= (vertical ? bounds.Height : bounds.Width) - bar.Arrow) arrows++;
                }
                Check(arrows == 0, "Arrow buttons blend completely into the control background: " + path + "; " + bounds + "; arrow=" + bar.Arrow + "; thumb=" + bar.Start + ":" + bar.End + "; changed=" + arrows + "; background=" + control.BackColor + "; pixel=" + image.GetPixel(bounds.Left, bounds.Top));
                Check(thumb ? changed > 0 && changed <= JanusTheme.P(7) * (vertical ? bounds.Height : bounds.Width) : changed == 0,
                    thumb ? "Overflow shows only a slim thumb, with no contrasting track" : "Content that fits shows no scrollbar decoration");
            }
        }
        private static void Run(string root)
        {
            using (var host = new Form { Opacity = 0, AutoScaleMode = AutoScaleMode.None, ClientSize = new Size(820, 600) })
            using (var text = new TextBox { Multiline = true, WordWrap = false, ScrollBars = ScrollBars.Both, BorderStyle = BorderStyle.None,
                Location = new Point(20, 20), Size = new Size(360, 150), Font = JanusTheme.Font(10), BackColor = JanusTheme.Paper,
                Text = string.Join("\r\n", Enumerable.Range(0, 140).Select(n => n + " " + new string('x', 180))) })
            using (var empty = new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                Location = new Point(20, 190), Size = new Size(360, 80), BackColor = JanusTheme.Input, Text = "内容较短" })
            using (var list = new JanusTemplateList { Location = new Point(410, 20), Size = new Size(260, 180) })
            using (var panel = new Panel { AutoScroll = true, Location = new Point(410, 230), Size = new Size(260, 150), BackColor = JanusTheme.Panel })
            {
                JanusScrollbars.Attach(text); JanusScrollbars.Attach(text); JanusScrollbars.Attach(empty); JanusScrollbars.Attach(panel);
                list.Items.AddRange(Enumerable.Range(0, 80).Select(n => (object)("模板 " + n)).ToArray());
                panel.Controls.Add(new Panel { Size = new Size(500, 1000), BackColor = JanusTheme.Panel });
                host.Controls.AddRange(new Control[] { text, empty, list, panel }); host.Show(); Application.DoEvents();
                Check(Read(text, true).Maximum > Read(text, true).Page && Read(text, false).Maximum > Read(text, false).Page, "Both native scroll directions still represent overflowing text");
                Surface(text, true, true, Path.Combine(root, "paper-vertical.png"));
                Surface(text, false, true, Path.Combine(root, "paper-horizontal.png"));
                Surface(empty, true, false, Path.Combine(root, "short-input.png"));
                Surface(list, true, true, Path.Combine(root, "template-list.png"));
                Surface(panel, true, true, Path.Combine(root, "variable-panel.png"));
                int first = SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32();
                SendMessage(text.Handle, 0x115, new IntPtr(3), IntPtr.Zero);
                Check(SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32() > first, "Page scrolling still changes visible text");
                SendMessage(text.Handle, 0x114, new IntPtr(3), IntPtr.Zero);
                Check(Read(text, false).Position > 0, "Horizontal page scrolling remains functional");
                text.Select(text.TextLength, 0); text.ScrollToCaret();
                Check(SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32() > 80, "Caret navigation can still reach the final lines");
                text.Select(0, 0); text.ScrollToCaret();
                Check(SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32() == 0, "Caret navigation can return to the start");
                text.Focus(); SendMessage(text.Handle, 0x100, new IntPtr((int)Keys.PageDown), IntPtr.Zero); SendMessage(text.Handle, 0x101, new IntPtr((int)Keys.PageDown), IntPtr.Zero);
                Check(SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32() > 0, "Page Down keyboard navigation still scrolls the editor");
                text.Select(0, 0); text.ScrollToCaret();
                SendMessage(text.Handle, 0x20A, new IntPtr(unchecked(-120 << 16)), IntPtr.Zero);
                Check(SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32() > 0, "Mouse wheel still scrolls the editor");
                SendMessage(text.Handle, 0x115, new IntPtr(5 | (40 << 16)), IntPtr.Zero); SendMessage(text.Handle, 0x115, new IntPtr(4 | (40 << 16)), IntPtr.Zero);
                Check(SendMessage(text.Handle, 0xCE, IntPtr.Zero, IntPtr.Zero).ToInt32() >= 30, "Native thumb-tracking position updates still scroll the content");
                list.TopIndex = 40; Check(list.TopIndex == 40 && Read(list, true).Position > 0, "List scrolling and native position remain synchronized");
                panel.AutoScrollPosition = new Point(0, 200);
                Check(panel.AutoScrollPosition.Y == -200 && Read(panel, true).Position == 200, "Variable panel keeps its native scrolling and child positioning");
                text.BorderStyle = BorderStyle.FixedSingle; Application.DoEvents();
                Surface(text, true, true, Path.Combine(root, "recreated-editor.png"));
                text.BackColor = JanusTheme.Input; text.ForeColor = JanusTheme.Ink;
                Surface(text, true, true, Path.Combine(root, "dark-editor.png"));
                using (var native = Image(text))
                using (var bitmap = new Bitmap(text.Width, text.Height))
                {
                    text.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    Check(bitmap.GetPixel(text.Width - 4, 5).ToArgb() == text.BackColor.ToArgb(), "Managed form screenshots also preserve the seamless scrollbar surface");
                }
            }
            Application.DoEvents();
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "scroll-surfaces-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                Run(root); Console.WriteLine("PASS: " + checks + " scrollbar checks; native vertical/horizontal scrolling, wheel, caret, list and panel positions, handle recreation and light/dark surfaces; isolated windows only."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
