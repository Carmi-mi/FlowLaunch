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
    internal static class PageLayoutTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target); }
        private static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
        private static IEnumerable<Control> Descendants(Control parent) { foreach (Control child in parent.Controls) { yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
        private static void Click(Control page, string text) { Descendants(page).OfType<FlowButton>().Single(b => b.Text == text).PerformClick(); Application.DoEvents(); }
        private static Rectangle InRoot(Form root, Control child) { return root.RectangleToClient(child.RectangleToScreen(child.ClientRectangle)); }
        private static void CheckLines(PromptComposer form, string output)
        {
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                int footer = form.Height - FlowTheme.P(form.Width < FlowTheme.P(1160) ? 136 : 102);
                Check(image.GetPixel(FlowTheme.P(224), FlowTheme.P(140)).ToArgb() == FlowTheme.Divider.ToArgb(), "Both pages keep the same vertical sidebar divider");
                Check(image.GetPixel(FlowTheme.P(300), FlowTheme.P(160)).ToArgb() == FlowTheme.Divider.ToArgb(), "Both pages keep the same content header divider");
                Check(image.GetPixel(FlowTheme.P(230), footer).ToArgb() == FlowTheme.Divider.ToArgb(), "Both pages keep the same content footer baseline");
                Check(image.GetPixel(FlowTheme.P(30), FlowTheme.P(112)).ToArgb() == FlowTheme.Divider.ToArgb(), "Both pages retain the brand separator in the sidebar");
                image.Save(output);
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                string root = Path.Combine(args[0], "page-layout-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                var definitions = new[] { "WRITING", "CODING" }.Select(name => new PromptWorkflows.WorkflowDefinition {
                    name = name, directory = "", templates = new[] { new PromptWorkflows.WorkflowTemplate { id = name, name = name, content = "正文：{{任务描述}}" } }
                }).ToList();
                string bundle = Path.Combine(root, "defaults.json"); File.WriteAllText(bundle, new JavaScriptSerializer().Serialize(definitions));
                var store = new WorkflowStore(Path.Combine(root, "workflows.json"), bundle, root);
                using (var form = new PromptComposer("WRITING", store.Templates(store.Load()).Where(t => t.Tags.Contains("WRITING")).ToList(), root, new FillingPresetStore(Path.Combine(root, "presets.json")), store))
                {
                    form.Opacity = 0; form.Show(); Application.DoEvents();
                    IntPtr handle = form.Handle;
                    Check((GetWindowLong(handle, -20) & 0x02000000) != 0, "The root window composes descendant painting in one buffer");
                    Field<Dictionary<string, TextBox>>(form, "values")["任务描述"].Text = "保留填写草稿";
                    var preview = Field<TextBox>(form, "preview"); preview.Text = "保留手工预览";
                    Check(Field<FlowCard>(form, "previewCard").Detail == "", "Editing the preview does not introduce a character count");
                    foreach (var size in new[] { new Size(1000, 720), new Size(1180, 800), new Size(1440, 960) })
                    {
                        form.Size = new Size(FlowTheme.P(size.Width), FlowTheme.P(size.Height)); Application.DoEvents();
                        Rectangle sidebarList = InRoot(form, Field<ListBox>(form, "workflows"));
                        Rectangle sidebarSearch = InRoot(form, Field<FlowInput>(form, "searchFrame"));
                        CheckLines(form, Path.Combine(root, "filling-" + size.Width + ".png"));
                        form.ManageLibrary(); Application.DoEvents();
                        var manager = Field<WorkflowManager>(form, "managementView");
                        Check(InRoot(form, Field<ListBox>(manager, "workflows")).Location == sidebarList.Location, "Management workflow rows start at the same sidebar coordinates");
                        Check(InRoot(form, Field<FlowInput>(manager, "workflowSearchFrame")) == sidebarSearch, "Management search uses the same sidebar geometry");
                        Check(Field<ListBox>(manager, "workflows").ItemHeight == Field<ListBox>(form, "workflows").ItemHeight, "Both workflow lists use matching row heights");
                        var back = Field<FlowButton>(manager, "close");
                        Check(back.Visible && back.Text == "返回" && InRoot(form, back).Right < FlowTheme.P(224), "The return action lives in the lower-left sidebar");
                        Check(!Field<FlowButton>(form, "back").Visible && !Descendants(form).OfType<FlowButton>().Any(b => b.Text == "打开保存位置" || b.Visible && b.Text == "返回填写"), "The old save-location and header-return actions are absent");
                        CheckLines(form, Path.Combine(root, "management-" + size.Width + ".png"));
                        var host = Field<Panel>(form, "managementHost"); Click(manager, "返回");
                        Check(Field<WorkflowManager>(form, "managementView") == null && preview.Text == "保留手工预览", "Return preserves the manual preview in the original filling page");
                        form.ManageLibrary(); Check(Field<Panel>(form, "managementHost") == host, "Repeated navigation reuses the existing content host");
                        Click(Field<WorkflowManager>(form, "managementView"), "返回");
                    }
                    form.ManageLibrary(); var view = Field<WorkflowManager>(form, "managementView");
                    Field<TextBox>(view, "workflowSearch").Text = "COD";
                    Check(Field<ListBox>(view, "workflows").Items.Count == 1 && Field<TextBox>(view, "workflowName").Text == "WRITING", "Filtering the management sidebar preserves the current editor draft");
                    Field<ListBox>(view, "workflows").SelectedIndex = 0; Field<TextBox>(view, "workflowSearch").Text = "";
                    Check(Field<TextBox>(view, "workflowName").Text == "CODING", "Selecting a filtered workflow opens that workflow in place");
                    Field<TextBox>(view, "templateName").Text = "未保存的名称"; Click(view, "返回");
                    Check(form.ActiveInlinePage != null && Field<WorkflowManager>(form, "managementView") == view, "The new return button retains the unsaved-changes confirmation");
                    Click(form.ActiveInlinePage, "取消");
                    Check(view.HasUnsavedChanges && Field<TextBox>(view, "templateName").Text == "未保存的名称", "Canceling return preserves management edits");
                    Click(view, "返回"); Click(form.ActiveInlinePage, "放弃修改");
                    Check(form.ActiveInlinePage == null && Field<WorkflowManager>(form, "managementView") == null && preview.Text == "保留手工预览", "Discarding returns through the same window without changing the filling draft");
                    Check(form.Handle == handle && Field<Dictionary<string, TextBox>>(form, "values")["任务描述"].Text == "保留填写草稿", "All page switches keep the root handle and exact filling input");
                }
                Console.WriteLine("PASS: " + checks + " shared-sidebar, return, separator, draft and buffered-navigation checks; isolated fixtures only."); return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
