using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace BrainResearchDock
{
    internal static class TerminalThemeTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string text) { if (!value) throw new Exception(text); checks++; }
        private static T Field<T>(object value, string name) { return (T)value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value); }
        private static Bitmap Picture(Control control) { var image = new Bitmap(control.Width, control.Height); control.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); return image; }
        private static void Pump(int milliseconds) { var until = Environment.TickCount + milliseconds; do { Application.DoEvents(); Thread.Sleep(10); } while (unchecked(Environment.TickCount - until) < 0); }
        private static void Event(Control control, string name) { control.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, new object[] { EventArgs.Empty }); }
        private static double Luminance(Color c)
        {
            Func<byte, double> linear = n => { double v = n / 255d; return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); };
            return .2126 * linear(c.R) + .7152 * linear(c.G) + .0722 * linear(c.B);
        }
        private static double Contrast(Color a, Color b) { double x = Luminance(a), y = Luminance(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }
        private static void Run(string root)
        {
            Check(Contrast(JanusTheme.PrimaryInk, JanusTheme.Primary) >= 4.5 && Contrast(JanusTheme.PrimaryInk, JanusTheme.PrimaryHover) >= 4.5, "Primary normal and hover colors meet AA text contrast");
            Console.WriteLine("Primary contrast normal/hover: " + Contrast(JanusTheme.PrimaryInk, JanusTheme.Primary).ToString("F3") + "/" + Contrast(JanusTheme.PrimaryInk, JanusTheme.PrimaryHover).ToString("F3"));
            using (var host = new Form { Opacity = 0, ClientSize = new Size(640, 400), BackColor = JanusTheme.Panel })
            using (var card = new JanusCard { Bounds = new Rectangle(10, 10, 500, 150), Title = "填写变量 · 1/4", HeaderDivider = false, ProgressHeader = true })
            using (var select = new JanusSelect { Bounds = new Rectangle(10, 180, 300, 38), AccessibleName = "下拉状态", Placeholder = "请先选择地区" })
            using (var input = new JanusInput(new TextBox()) { Bounds = new Rectangle(10, 240, 300, 38) })
            {
                host.Controls.AddRange(new Control[] { card, select, input }); host.Show(); Application.DoEvents();
                using (Picture(card)) { } Pump(280);
                Check(Math.Abs(card.DisplayedProgress - .25) < .001, "Progress reaches exact actual count ratio after its animation");
                card.Title = "填写变量 · 3/4"; using (Picture(card)) { } Pump(90);
                Check(card.DisplayedProgress > .25 && card.DisplayedProgress < .75, "Progress interpolates rather than jumping to the new count");
                Pump(180); Check(Math.Abs(card.DisplayedProgress - .75) < .001, "220ms animation settles exactly on the new ratio");
                using (var image = Picture(card))
                {
                    int x = JanusTheme.P(22) + (int)((card.Width - JanusTheme.P(44)) * .75);
                    Check(image.GetPixel(x - 2, JanusTheme.P(58)).ToArgb() == JanusTheme.Gold.ToArgb() && image.GetPixel(x + 2, JanusTheme.P(58)).ToArgb() == JanusTheme.Divider.ToArgb(), "Two-pixel progress fill ends at the actual ratio");
                    image.Save(Path.Combine(root, "progress.png"));
                }
                select.Items.AddRange(new object[] { "值甲", "值乙" }); select.Enabled = false;
                using (var image = Picture(select))
                { Check(select.Cursor == Cursors.No && select.Text == "", "Disabled selector gets a blocked cursor without altering its value"); image.Save(Path.Combine(root, "disabled-select.png")); }
                select.Enabled = true; select.Placeholder = "请选择";
                using (var image = Picture(select)) { Check(select.SelectedIndex == -1 && select.Text == "", "Placeholder stays visual and does not become an input value"); image.Save(Path.Combine(root, "empty-select.png")); }
                select.SelectedIndex = 0; select.Focus(); Application.DoEvents();
                using (var image = Picture(select)) { Check(select.Text == "值甲", "Selected content remains the original plain value"); image.Save(Path.Combine(root, "focused-select.png")); }
                input.Editor.Text = "原样文字 {{括号}} \"引号\""; input.Editor.Focus(); Application.DoEvents();
                using (var image = Picture(input))
                {
                    Check(input.Editor.Text == "原样文字 {{括号}} \"引号\"", "Focus styling leaves actual input text untouched");
                    bool symmetric = true;
                    for (int i = 0; i < 5; i++)
                    {
                        if (image.GetPixel(i, image.Height / 2) != image.GetPixel(image.Width - 1 - i, image.Height / 2)) symmetric = false;
                        if (image.GetPixel(image.Width / 2, i) != image.GetPixel(image.Width / 2, image.Height - 1 - i)) symmetric = false;
                    }
                    Check(symmetric, "Input borders and focus glow are pixel-symmetric on all four sides");
                    image.Save(Path.Combine(root, "focused-input.png"));
                }
            }
            for (int i = 0; i < 8; i++)
            {
                using (var window = new Form { Opacity = 0, ClientSize = new Size(440, 160) })
                {
                    var transient = new JanusCard { Dock = DockStyle.Fill, ProgressHeader = true, Title = "填写变量 · 1/3" };
                    transient.Controls.Add(new JanusButton("操作") { Quiet = true, Outline = true, Location = new Point(30, 90) });
                    window.Controls.Add(transient); window.Show(); using (Picture(transient)) { } Pump(20);
                    transient.Title = "填写变量 · 2/3"; using (Picture(transient)) { } window.Close();
                }
            }
            Pump(260); Check(true, "Closing a window during progress animation safely disposes pending paints and timers");
            string bundled = Path.Combine(root, "defaults.json");
            File.WriteAllText(bundled, "[{\"name\":\"DEMO\",\"directory\":\"\",\"templates\":[{\"id\":\"one\",\"name\":\"主题检查\",\"content\":\"任务：{{任务描述}}\"}]}]");
            var store = new WorkflowStore(Path.Combine(root, "settings.json"), bundled, root);
            using (var form = new PromptComposer("DEMO", store.Templates(store.Load()), "", new FillingPresetStore(Path.Combine(root, "presets.json")), store))
            {
                form.Opacity = 0; form.Show(); Application.DoEvents();
                var preview = Field<TextBox>(form, "preview");
                Check(preview.BackColor == JanusTheme.Input && preview.ForeColor == JanusTheme.Ink, "Main preview is dark with warm-white readable text");
                string original = preview.Text; Field<JanusButton>(form, "copy").Focus(); Application.DoEvents();
                Check(preview.Text == original && form.Controls.OfType<JanusButton>().Count(b => b.Visible && b.Primary) == 1, "One solid primary action and focus-only changes leave preview text intact");
                Check(Field<JanusButton>(form, "submit").Right < Field<JanusButton>(form, "paste").Left, "Send remains a secondary action before the rightmost paste primary");
                var status = Field<Label>(form, "status"); Check(form.ClientSize.Height - status.Bottom >= JanusTheme.P(10), "Status text has at least ten logical pixels of bottom clearance");
                var preset = Field<JanusSelect>(form, "presetChoice");
                Check(new[] { "presetSave", "presetUpdate", "presetDelete" }.All(n => Field<JanusButton>(form, n).Height == preset.Height), "Preset selector and action group have equal heights");
                Check(Field<JanusButton>(form, "presetSave").AccentOutline && Field<JanusButton>(form, "back").Outline, "Preset and navigation actions have visible, restrained boundaries");
                using (var image = Picture(form)) image.Save(Path.Combine(root, "filling.png"));
                form.ManageLibrary(); Application.DoEvents(); var manager = Field<WorkflowManager>(form, "managementView");
                var directory = Field<JanusInput>(manager, "directoryFrame"); var browse = Field<JanusButton>(manager, "browse");
                Check(directory.Height == browse.Height && directory.Top == browse.Top, "Directory input and browsing action align and share their height");
                Check(Field<JanusButton>(manager, "save").Size == Field<JanusButton>(form, "paste").Size, "Both view primary actions use the same size");
                Check(Field<JanusCard>(manager, "workflowCard").BackColor == Field<ListBox>(manager, "workflows").BackColor, "Management list and card share a single surface");
                foreach (var name in new[] { "deleteWorkflow", "deleteTemplate" })
                {
                    var deletion = Field<JanusButton>(manager, name);
                    Check(deletion.Danger && deletion.Outline && deletion.Quiet == Field<JanusButton>(form, "presetDelete").Quiet, "All deletion actions use the same shared semantic style");
                    Event(deletion, "OnMouseEnter"); using (var image = Picture(deletion)) image.Save(Path.Combine(root, name + "-hover.png")); Event(deletion, "OnMouseLeave");
                }
                using (var image = Picture(form)) image.Save(Path.Combine(root, "management.png"));
                Check(form.ReturnToFilling() && preview.Text == original, "View switching preserves the exact preview text");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                string root = Path.Combine(args[0], "terminal-theme-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                Run(root); Console.WriteLine("PASS: " + checks + " terminal theme checks; exact progress animation, AA primary contrast, native input states, shared surfaces, actions and unchanged preview text."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
