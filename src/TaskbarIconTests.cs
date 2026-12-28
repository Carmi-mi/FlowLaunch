using System;
using System.Collections;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class TaskbarIconTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr kind, IntPtr dpi);
        private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        private static void CheckNativeIcons(Form form, string output, string stage)
        {
            foreach (int kind in new[] { 0, 1 })
            {
                IntPtr handle = SendMessage(form.Handle, 0x007F, new IntPtr(kind), IntPtr.Zero);
                Check(handle != IntPtr.Zero, stage + ": Windows receives an explicit " + (kind == 0 ? "small" : "large") + " window icon");
                using (var bitmap = Icon.FromHandle(handle).ToBitmap())
                {
                    int teal = 0, white = 0;
                    for (int y = 0; y < bitmap.Height; y++)
                        for (int x = 0; x < bitmap.Width; x++)
                        {
                            Color pixel = bitmap.GetPixel(x, y);
                            if (pixel.A > 200 && Math.Abs(pixel.R - 20) < 12 && Math.Abs(pixel.G - 125) < 12 && Math.Abs(pixel.B - 137) < 12) teal++;
                            if (pixel.A > 200 && pixel.R > 240 && pixel.G > 240 && pixel.B > 240) white++;
                        }
                    Check(teal > bitmap.Width * bitmap.Height / 3 && white > bitmap.Width * bitmap.Height / 25, stage + ": native taskbar icon is the teal F brand instead of the Windows default");
                    bitmap.Save(Path.Combine(output, stage + "-" + kind + ".png"));
                }
            }
        }
        private static void Run(Form form, string output, string prefix)
        {
            using (form)
            {
                form.Opacity = 0; form.Show(); Application.DoEvents();
                Check(form.ShowInTaskbar && form.Icon != null, "The filling window exposes its branded taskbar icon");
                CheckNativeIcons(form, output, prefix + "-filling");
                form.WindowState = FormWindowState.Minimized; form.WindowState = FormWindowState.Normal;
                Application.DoEvents(); CheckNativeIcons(form, output, prefix + "-restored");
                // WinForms rebuilds the native handle when ShowInTaskbar changes.
                form.ShowInTaskbar = false; form.ShowInTaskbar = true; Application.DoEvents();
                CheckNativeIcons(form, output, prefix + "-recreated");
                form.GetType().GetMethod("ManageLibrary", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
                Application.DoEvents(); CheckNativeIcons(form, output, prefix + "-management");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles(); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                string output = Path.Combine(args[0], "taskbar-icons-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(output);
                var templates = new System.Collections.Generic.List<PromptTemplate> { new PromptTemplate { Name = "Fixture", Content = "Fixture", Tags = new[] { "WRITING" } } };
                Run(new PromptComposer("WRITING", templates, output), output, "source");
                if (args.Length > 1)
                {
                    Assembly package = Assembly.LoadFrom(Path.GetFullPath(args[1]));
                    Check(package.GetManifestResourceNames().OrderBy(name => name).SequenceEqual(new[] { "FlowLaunch.ico", "FlowMark.png" }), "The shipped executable embeds both shared brand resources");
                    Type templateType = package.GetType("FlowLaunch.PromptTemplate", true);
                    var list = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(templateType));
                    object template = Activator.CreateInstance(templateType, true);
                    templateType.GetField("Name", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(template, "Fixture");
                    templateType.GetField("Content", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(template, "Fixture");
                    templateType.GetField("Tags", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(template, new[] { "WRITING" }); list.Add(template);
                    var form = (Form)Activator.CreateInstance(package.GetType("FlowLaunch.PromptComposer", true), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { "WRITING", list, output }, null);
                    Run(form, output, "package");
                }
                Console.WriteLine("PASS: " + checks + " taskbar icon checks; native small/large icons, minimize/restore, handle recreation and same-window management; isolated fixtures only."); return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
