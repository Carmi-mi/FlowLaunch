using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class InlineManagementTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
        private static int Windows() { return Application.OpenForms.Cast<Form>().Count(form => form.TopLevel && form.Visible); }
        private static void Set(WorkflowManager view, string field, string text) { Field<TextBox>(view, field).Text = text; }
        private static WorkflowManager View(PromptComposer form) { return Field<WorkflowManager>(form, "managementView"); }
        private static Dictionary<string, TextBox> Inputs(PromptComposer form) { return Field<Dictionary<string, TextBox>>(form, "values"); }
        private static void Save(WorkflowManager view) { Field<FlowButton>(view, "save").PerformClick(); Application.DoEvents(); }
        private static WorkflowStore Store(string root)
        {
            string bundled = Path.Combine(root, "defaults.json");
            var data = new StoredWorkflowDocument { version = 2, shared_variables = new Dictionary<string, VariableDefinition> {
                { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "EUR" }, @default = "USA" } },
                { "中性化方式", new VariableDefinition { type = "select", options = new[] { "NONE", "INDUSTRY" }, optional = true } }
            }, workflows = new List<PromptWorkflows.WorkflowDefinition> {
                new PromptWorkflows.WorkflowDefinition { name = "FIRST", directory = ".", templates = new[] {
                    new PromptWorkflows.WorkflowTemplate { id = "one", name = "第一模板", content = "任务：{{任务描述}}\n地区：{{地区}}\n中性化：{{中性化方式}}" },
                    new PromptWorkflows.WorkflowTemplate { id = "two", name = "第二模板", content = "第二个：{{任务描述}}" }
                } },
                new PromptWorkflows.WorkflowDefinition { name = "SECOND", directory = ".", templates = new[] { new PromptWorkflows.WorkflowTemplate { id = "other", name = "其他模板", content = "其他正文" } } }
            } };
            File.WriteAllText(bundled, new JavaScriptSerializer().Serialize(data));
            return new WorkflowStore(Path.Combine(root, "user.json"), bundled, root);
        }
        private static void InlineOwner(PromptComposer form, Action open, bool variableEditor)
        {
            var view = View(form);
            IntPtr handle = form.Handle;
            int windows = Windows();
            open(); Application.DoEvents();
            var page = form.ActiveInlinePage;
            Check(page != null && (variableEditor ? page is VariableEditor : page is PreviewEditor), "Requested editor opens in the existing management window");
            Check(!page.TopLevel && page.TopLevelControl == form && !page.TopMost && form.Handle == handle && Windows() == windows, "Nested editor shares the root window without adding a top-level window");
            form.CloseInlinePage(DialogResult.Cancel); Application.DoEvents();
            Check(form.ActiveInlinePage == null && View(form) == view && view.Visible && form.Handle == handle, "Closing nested editor returns to the same embedded management page");
        }
        private static void Run(string root)
        {
            var store = Store(root); var templates = store.Templates(store.Load()).Where(t => t.Tags.Contains("FIRST")).ToList();
            using (var form = new PromptComposer("FIRST", templates, root, new FillingPresetStore(Path.Combine(root, "presets.json")), store))
            {
                form.Opacity = 0;
                form.Show(); Application.DoEvents(); IntPtr handle = form.Handle; int windows = Windows();
                foreach (var size in new[] { form.MinimumSize, new Size(FlowTheme.P(1120), FlowTheme.P(820)), new Size(FlowTheme.P(1440), FlowTheme.P(960)) })
                {
                    form.Size = size; form.PerformLayout();
                    var presetChoice = Field<FlowSelect>(form, "presetChoice"); var inputArea = Field<Panel>(form, "fields");
                    Check(presetChoice.Left >= FlowTheme.P(180) && presetChoice.Top >= FlowTheme.P(12) && presetChoice.Bottom <= FlowTheme.P(58) && inputArea.Top > presetChoice.Bottom, "Preset controls never overlap the title or variable inputs");
                    Check(Field<TextBox>(form, "preview").Height >= Field<TextBox>(form,"preview").Font.Height*3, "Compact preview retains at least three readable lines before in-page expansion");
                }
                form.Size = new Size(FlowTheme.P(1120), FlowTheme.P(820));
                using (var image = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(root, "filling-layout.png")); }
                Inputs(form)["任务描述"].Text = "填写草稿\r\n第二行保留";
                Field<Dictionary<string, FlowSelect>>(form, "selectors")["地区"].Text = "EUR";
                Field<Dictionary<string, FlowSelect>>(form, "selectors")["中性化方式"].Text = "INDUSTRY";
                var preset = form.SaveFillingPreset();
                var preview = Field<TextBox>(form, "preview"); preview.Text += "\r\n手工追加 {{保留}}"; string manual = preview.Text;
                var input = Inputs(form)["任务描述"]; IntPtr inputHandle = input.Handle;
                form.ManageLibrary(); Application.DoEvents(); var view = View(form);
                Check(form.Handle == handle && Windows() == windows && view != null && !view.TopLevel && view.TopLevelControl == form, "Opening management embeds it inside the same native window");
                Check(!preview.Visible && !form.TopMost, "Filling controls hide behind an ordinary management page");
                Check(Field<FlowButton>(view, "close").Visible && Field<FlowButton>(view, "close").Text == "返回" && !Field<FlowButton>(form, "back").Visible, "Management has one lower-left return action and no header return button");
                Check(Field<FlowButton>(view, "variableSettings").Parent == Field<FlowCard>(view, "editorCard"), "Variable settings action is inside the editor card and cannot be hidden behind it");
                var blocked = new KeyEventArgs(Keys.Control | Keys.Enter);
                typeof(PromptComposer).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { blocked });
                Check(blocked.SuppressKeyPress && View(form) == view, "Management page suppresses the filling-page delivery shortcut");
                form.ManageLibrary(); Check(View(form) == view && Windows() == windows, "Repeated management clicks do not create another window or view");
                using (var image = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(Path.Combine(root, "inline-management.png")); }
                InlineOwner(form, () => Field<FlowButton>(view, "variableSettings").PerformClick(), true);
                InlineOwner(form, () => Field<FlowInput>(view, "contentFrame").Controls.OfType<FlowButton>().Single().PerformClick(), false);
                Check(form.ReturnToFilling() && form.Handle == handle && input.Handle == inputHandle && preview.Text == manual, "Returning without edits preserves filling controls and manual preview in place");
                form.ManageLibrary(); view = View(form); Set(view, "templateName", "未保存名称");
                Check(!form.ReturnToFilling(DialogResult.Cancel) && View(form) == view, "Canceling leave keeps unsaved management edits visible");
                Check(form.ReturnToFilling(DialogResult.No) && store.Load()[0].templates[0].name == "第一模板" && preview.Text == manual, "Discarding management edits preserves stored data and filling draft");
                form.ManageLibrary(); view = View(form); Set(view, "templateName", "更新后的名称"); Save(view);
                Check(View(form) == null && form.Handle == handle && Field<PromptTemplate>(form, "current").SourceId == "one" && Field<PromptTemplate>(form, "current").Name == "更新后的名称", "Save returns to the same selected template identity after renaming");
                Check(Inputs(form)["任务描述"].Text == "填写草稿\r\n第二行保留" && preview.Text == manual, "Saved name changes preserve variable values and manual preview");
                Check(store.Load()[0].templates[0].content == "任务：{{任务描述}}\n地区：{{地区}}\n中性化：{{中性化方式}}", "Renaming alone does not rewrite template content or line endings");
                Check(Field<FlowSelect>(form, "presetChoice").SelectedIndex >= 0 && Field<FlowButton>(form, "presetUpdate").Enabled, "Returning after save keeps the selected filling preset available for updates");
                Check(Field<Label>(form, "status").Text == "", "Saving management no longer adds an updated-library message to the footer");
                form.ManageLibrary(); view = View(form); Set(view, "content", "更新：{{任务描述}}\n新项：{{新字段}}"); Save(view);
                Check(Inputs(form).ContainsKey("新字段") && Inputs(form)["任务描述"].Text.Contains("填写草稿") && !preview.Text.Contains("手工追加"), "Changed template bodies rebuild preview while retaining matching inputs");
                form.ManageLibrary(); view = View(form); Set(view, "workflowName", "RENAMED"); Save(view);
                Check(Field<string>(form, "group") == "RENAMED" && Inputs(form)["任务描述"].Text.Contains("填写草稿") && form.Handle == handle, "Renaming the current workflow refreshes context without opening or closing a window");
                form.ManageLibrary(); view = View(form); Set(view, "templateName", "快捷键保存后返回");
                var shortcut = new KeyEventArgs(Keys.Control | Keys.S);
                typeof(PromptComposer).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { shortcut });
                Check(shortcut.SuppressKeyPress && View(form) == null && Field<PromptTemplate>(form, "current").Name == "快捷键保存后返回", "Ctrl+S saves and returns in the existing window");
                form.ManageLibrary(); view = View(form); Set(view, "templateName", "确认保存后返回");
                Check(form.ReturnToFilling(DialogResult.Yes) && Field<PromptTemplate>(form, "current").Name == "确认保存后返回", "Choosing save when leaving persists edits and returns");
                form.ManageLibrary(); view = View(form); Set(view, "templateName", "不应覆盖外部修改");
                var newer = store.Edit(); newer.Workflows[0].templates[0].name = "外部新版本"; store.Save(newer);
                Check(!view.SaveAll() && View(form) == view && store.Load()[0].templates[0].name == "外部新版本", "Revision conflict keeps management open and preserves external changes");
                Check(form.ReturnToFilling(DialogResult.No), "Conflicting unsaved edits can be discarded without changing the file");
                form.ManageLibrary(); view = View(form); view.DeleteTemplate(); Save(view);
                Check(Field<PromptTemplate>(form, "current").SourceId == "two" && Inputs(form)["任务描述"].Text == "", "Deleting the active template selects another without leaking its filling draft");
                form.ManageLibrary(); view = View(form); view.DeleteWorkflow(); Save(view);
                Check(Field<string>(form, "group") == "SECOND" && form.Visible && form.Handle == handle, "Deleting the current workflow switches to an available workflow in place");
                form.ManageLibrary(); view = View(form); view.DeleteWorkflow(); Save(view);
                Check(Field<PromptTemplate>(form, "current") == null && Field<ListBox>(form, "list").Items.Count == 0 && form.Visible, "Deleting every workflow leaves a usable empty filling view");
                form.ManageLibrary(); view = View(form); view.AddWorkflow(); view.AddTemplate(); Save(view);
                Check(Field<PromptTemplate>(form, "current") != null && form.Visible && form.Handle == handle, "Creating a workflow from empty state returns to its template in the same window");
                var active = typeof(PromptWorkflows).GetField("active", BindingFlags.Static | BindingFlags.NonPublic);
                try
                {
                    active.SetValue(null, form);
                    using (var sphere = new Form { TopMost = true })
                    {
                        form.WindowState = FormWindowState.Minimized; PromptWorkflows.OpenManager(sphere); Application.DoEvents();
                        Check(View(form) != null && form.WindowState != FormWindowState.Minimized && !form.TopMost && Windows() == windows, "Tray management reuses and restores the existing prompt window");
                        var existing = View(form); PromptWorkflows.OpenManager(sphere); Check(View(form) == existing, "Repeated tray entry does not duplicate management views");
                        form.Size = form.MinimumSize; Application.DoEvents();
                        var host = Field<Panel>(form, "managementHost");
                        Check(existing.Width == host.ClientSize.Width && existing.Height == host.ClientSize.Height && Field<FlowButton>(existing, "save").Bottom <= existing.ClientSize.Height, "Embedded management resizes with its existing window and keeps save visible");
                        Check(form.ReturnToFilling(), "Tray-opened management returns in place");
                    }
                }
                finally { active.SetValue(null, null); }
                Check(Windows() == windows, "Only the original top-level prompt window remains after all switches");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "inline-management-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                Run(root); Console.WriteLine("PASS: " + checks + " inline-management checks; isolated fixtures, same-window navigation, no Agent delivery."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
