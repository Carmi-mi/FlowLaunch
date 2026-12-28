using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class UiConsistencyTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target); }
        private static void Event(Control target, string name, EventArgs args) { target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, new object[] { args }); }
        private static Bitmap Image(Control control) { var result = new Bitmap(control.Width, control.Height); control.DrawToBitmap(result, new Rectangle(Point.Empty, result.Size)); return result; }
        private static bool Equal(Bitmap left, Bitmap right)
        {
            for (int y = 0; y < left.Height; y++) for (int x = 0; x < left.Width; x++) if (left.GetPixel(x, y) != right.GetPixel(x, y)) return false;
            return true;
        }
        private static void Buttons(string root)
        {
            using (var host = new Form())
            using (var normal = new FlowButton("操作") { Size = new Size(120, 40) })
            using (var quiet = new FlowButton("操作") { Quiet = true, Size = normal.Size, Location = new Point(130, 0) })
            {
                host.Controls.Add(normal); host.Controls.Add(quiet);
                using (var original = Image(normal))
                {
                    using (var other = Image(quiet))
                    {
                        other.Save(Path.Combine(root, "button-text.png"));
                        Check(!Equal(original, other), "Text and tonal actions have distinct deliberate hierarchy");
                        Check(other.GetPixel(2, 20).ToArgb() == host.BackColor.ToArgb(), "Text action has no persistent frame or filled surface: " + other.GetPixel(2, 20) + " / " + host.BackColor);
                        Check(original.GetPixel(2, 20).ToArgb() != host.BackColor.ToArgb(), "Secondary action retains a subtle tonal surface");
                        bool textVisible = false;
                        for (int y = 10; y < 30; y++) for (int x = 25; x < 95; x++) if (other.GetPixel(x, y).ToArgb() != host.BackColor.ToArgb()) textVisible = true;
                        Check(textVisible, "Text action label is always visible without hover");
                        other.Save(Path.Combine(root, "button-text.png"));
                        Event(quiet, "OnMouseEnter", EventArgs.Empty);
                        using (var hover = Image(quiet))
                        {
                            Check(!Equal(other, hover), "Text action hover adds a visible surface");
                            Event(quiet, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                            using (var pressed = Image(quiet)) Check(!Equal(hover, pressed), "Text action pressed state differs from hover");
                        }
                        Event(quiet, "OnMouseLeave", EventArgs.Empty);
                        using (var restored = Image(quiet)) Check(Equal(other, restored), "Leaving restores text action without hiding its label");
                    }
                    original.Save(Path.Combine(root, "button-normal.png"));
                    Event(normal, "OnMouseEnter", EventArgs.Empty);
                    using (var hover = Image(normal)) { Check(!Equal(original, hover), "Hover has visible feedback without revealing a previously hidden control"); hover.Save(Path.Combine(root, "button-hover.png")); }
                    Event(normal, "OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0));
                    using (var pressed = Image(normal)) { Check(!Equal(original, pressed), "Pressed state has its own surface"); pressed.Save(Path.Combine(root, "button-pressed.png")); }
                    normal.Enabled = false;
                    using (var disabled = Image(normal)) { Check(!Equal(original, disabled), "Disabled state remains visible and distinct"); disabled.Save(Path.Combine(root, "button-disabled.png")); }
                }
                normal.Enabled = true; normal.Primary = true;
                using (var primary = Image(normal))
                {
                    Event(normal, "OnMouseEnter", EventArgs.Empty);
                    using (var hover = Image(normal)) Check(!Equal(primary, hover), "Primary action also responds to hover");
                    normal.Primary = false; normal.Danger = true;
                    using (var danger = Image(normal)) Check(!Equal(primary, danger), "Destructive and primary actions use distinct semantic colors");
                }
                host.Opacity = 0; host.Show(); normal.Focus(); Application.DoEvents();
                using (var unfocused = Image(quiet))
                {
                    quiet.Focus(); Application.DoEvents();
                    using (var focused = Image(quiet))
                    {
                        Check(quiet.Focused && !Equal(unfocused, focused), "Text action keeps a visible keyboard focus ring");
                        Event(quiet, "OnKeyDown", new KeyEventArgs(Keys.Space));
                        using (var pressed = Image(quiet)) Check(!Equal(focused, pressed), "Space key gives text action pressed feedback");
                        Event(quiet, "OnKeyUp", new KeyEventArgs(Keys.Space));
                    }
                }
                normal.Focus();
                using (var gradient = new Panel { Size = new Size(280, 100) })
                {
                    gradient.Paint += delegate(object sender, PaintEventArgs e)
                    {
                        using (var fill = new System.Drawing.Drawing2D.LinearGradientBrush(gradient.ClientRectangle, FlowTheme.Panel, FlowTheme.Background, 0f)) e.Graphics.FillRectangle(fill, gradient.ClientRectangle);
                        using (var font = FlowTheme.Font(13)) FlowTheme.Text(e.Graphics, "不应出现在按钮内的标题", font, FlowTheme.GoldLight, new Rectangle(0, 0, 280, 28), ContentAlignment.MiddleLeft);
                    };
                    using (var backdrop = Image(gradient))
                    {
                        gradient.Controls.Add(quiet); quiet.Location = new Point(15, 45);
                        using (var action = Image(quiet))
                        {
                            Check(action.GetPixel(2, 20).ToArgb() == backdrop.GetPixel(17, 65).ToArgb(), "Text action inherits the actual gradient backdrop without a rectangular patch");
                            bool clean = true;
                            for (int y = 0; y < 8; y++) for (int x = 0; x < quiet.Width; x++) if (action.GetPixel(x, y) != backdrop.GetPixel(x + 15, y + 45)) clean = false;
                            Check(clean, "Repainting the parent surface does not duplicate its title inside text actions");
                        }
                        gradient.Controls.Remove(quiet);
                    }
                }
            }
        }
        private static void Bounds(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (!child.Visible) continue;
                if (child is FlowButton || child is FlowInput || child is FlowSelect)
                    Check(child.Width > 0 && child.Height > 0 && parent.ClientRectangle.Contains(child.Bounds), "Interactive control stays inside its container: " + child.AccessibleName + "/" + child.Text);
                Bounds(child);
            }
        }
        private static void Run(string root)
        {
            using (var checkbox = new FlowCheckBox { Text = "选填", Size = new Size(120, 30) })
            using (var original = Image(checkbox))
            {
                checkbox.Checked = true;
                using (var selected = Image(checkbox)) Check(!Equal(original, selected), "Themed checkbox preserves visible checked-state feedback");
                Check(checkbox.AutoCheck, "Themed checkbox retains normal keyboard and mouse toggle behavior");
            }
            string bundled = Path.Combine(root, "defaults.json");
            File.WriteAllText(bundled, "[{\"name\":\"EMPTY\",\"templates\":[{\"id\":\"plain\",\"name\":\"通用模板\",\"content\":\"任务：{{任务描述}}\"}]}]");
            var store = new WorkflowStore(Path.Combine(root, "settings.json"), bundled, root);
            Check(store.Load()[0].directory == null && store.Templates(store.Load())[0].Content == "任务：{{任务描述}}", "Legacy workflow without directory loads and projects only its template body");
            WorkflowApi.Execute(store, new WorkflowApi.Request { action = "workflow.upsert", data = new PromptWorkflows.WorkflowDefinition { name = "API_NO_DIR" } });
            Check(store.Load().Single(w => w.name == "API_NO_DIR").directory == "", "API creates workflow without a directory");
            WorkflowApi.Execute(store, new WorkflowApi.Request { action = "workflow.upsert", workflow = "EMPTY", data = new PromptWorkflows.WorkflowDefinition { directory = Path.Combine(root, "not-installed") } });
            Check(store.Templates(store.Load()).Count == 1, "Stale directory metadata does not block templates");
            WorkflowApi.Execute(store, new WorkflowApi.Request { action = "workflow.upsert", workflow = "EMPTY", data = new PromptWorkflows.WorkflowDefinition { directory = "" } });
            Check(store.Load()[0].directory == "", "API can explicitly clear an existing directory");
            using (var form = new PromptComposer("EMPTY", store.Templates(store.Load()), "", new FillingPresetStore(Path.Combine(root, "presets.json")), store))
            {
                form.Opacity = 0; form.Show(); Application.DoEvents();
                foreach (var size in new[] { form.MinimumSize, new Size(FlowTheme.P(1120), FlowTheme.P(820)), new Size(FlowTheme.P(1440), FlowTheme.P(960)) })
                {
                    form.Size = size; form.PerformLayout(); Bounds(form);
                    var actions = new[] { "tuning", "drag", "copy", "submit", "paste" }.Select(name => Field<FlowButton>(form, name)).ToArray();
                    for (int i = 1; i < actions.Length; i++) Check(!form.RectangleToClient(actions[i-1].RectangleToScreen(actions[i-1].ClientRectangle)).IntersectsWith(form.RectangleToClient(actions[i].RectangleToScreen(actions[i].ClientRectangle))), "Output actions do not overlap at supported widths");
                    var navigation = Field<FlowButton>(form, "manager");
                    Check(new[]{"copy","submit","paste"}.Select(n=>Field<FlowButton>(form,n)).All(action=>action.Top==Field<FlowButton>(form,"paste").Top && action.Height==Field<FlowButton>(form,"paste").Height),"Copy/send/paste actions share a baseline and height");
                    Check(navigation.Left==Field<FlowButton>(form,"tuning").Left && navigation.Bottom<Field<FlowButton>(form,"tuning").Top,"Management and settings remain separated in the sidebar footer");
                    Check(Field<FlowCard>(form,"taskCard").Top>=Field<ListBox>(form,"list").Bottom,"Task parameters begin below the template tabs");
                    using (var card = Image(Field<FlowCard>(form, "taskCard")))
                    {
                        bool noDivider = true;
                        for (int x = FlowTheme.P(24); x < card.Width - FlowTheme.P(24); x++) if (card.GetPixel(x, FlowTheme.P(58)).ToArgb() == FlowTheme.Border.ToArgb()) noDivider = false;
                        Check(noDivider, "Preset selector has no redundant header divider above it");
                    }
                    using (var image = Image(form))
                    {
                        int dividerY = Field<FlowSelect>(form,"deliveryClient").Top-FlowTheme.P(32);
                        bool continuous = true;
                        for (int x = FlowTheme.P(226); x < form.Width - FlowTheme.P(3); x++) if (image.GetPixel(x, dividerY).ToArgb() != FlowTheme.Divider.ToArgb()) continuous = false;
                        Check(continuous, "Content footer separator is continuous above target/action controls");
                        image.Save(Path.Combine(root, "filling-" + size.Width + ".png"));
                    }
                    form.ManageLibrary(); Application.DoEvents(); Bounds(form);
                    var manager = Field<WorkflowManager>(form, "managementView");
                    var save = Field<FlowButton>(manager, "save");
                    Check(Field<FlowButton>(manager,"location").Top==save.Top && save.Top>Field<FlowCard>(manager,"editorCard").Bottom,"Management actions share a clear footer row below the editor");
                    Check(Field<TextBox>(manager, "directory").Text == "", "Optional directory input remains visibly empty rather than silently filling a root path");
                    using (var image = Image(form))
                    {
                        bool continuous = true; int dividerY = form.PointToClient(manager.PointToScreen(new Point(0,manager.Height-FlowTheme.P(104)+FlowTheme.P(1)))).Y;
                        for (int x = FlowTheme.P(3); x < form.Width - FlowTheme.P(3); x++) if (image.GetPixel(x, dividerY).ToArgb() != FlowTheme.Divider.ToArgb()) continuous = false;
                        Check(continuous, "Embedded management retains a continuous separator above its actions");
                        image.Save(Path.Combine(root, "management-" + size.Width + ".png"));
                    }
                    Check(form.ReturnToFilling(), "Audit navigation returns without writing configuration");
                }
                using (var image = Image(form)) image.Save(Path.Combine(root, "filling.png"));
            }
            using (var manager = new WorkflowManager(store, "EMPTY", "plain"))
            {
                manager.Opacity = 0; manager.Show(); manager.AddWorkflow(); manager.AddTemplate();
                Check(manager.Document.Workflows.Last().directory == "" && manager.SaveAll(), "UI adds and saves workflow and template without selecting a directory");
            }
            using (var editor = new VariableEditor(store.Load()[0].templates[0]))
            {
                editor.Opacity = 0; editor.Show(); Application.DoEvents(); Bounds(editor);
                editor.Size = editor.MinimumSize; Application.DoEvents(); Bounds(editor);
            }
            using (var editor = new PreviewEditor("第一行\r\n第二行"))
            {
                editor.Opacity = 0; editor.Show(); Application.DoEvents(); Bounds(editor);
                editor.Size = editor.MinimumSize; Application.DoEvents(); Bounds(editor);
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "ui-audit-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                Buttons(root); Run(root); Console.WriteLine("PASS: " + checks + " UI consistency checks; optional directory, button states and container bounds; isolated fixtures, no Agent delivery."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
