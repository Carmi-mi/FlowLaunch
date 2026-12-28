using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class WorkflowStoreTests
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static int checks;
        private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); checks++; }
        private static TextBox Box(WorkflowManager manager, string name) { return (TextBox)typeof(WorkflowManager).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager); }
        private static void RegionalChoices(WorkflowStore store, string output)
        {
            var definition = new PromptWorkflows.WorkflowTemplate { id = "regional-market", name = "地区股票池", content = "股票池 {{股票池}}，地区 {{地区}}，Delay {{Delay}}，中性化 {{中性化方式}}", variables = new Dictionary<string, VariableDefinition> {
                { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "EUR", "GLB", "TWN" } } },
                { "股票池", new VariableDefinition { type = "select", options = new[] { "TOP3000", "TOP500", "TOP2500", "MINVOL1M" }, depends_on = "地区", options_by_value = new Dictionary<string, string[]> {
                    { "USA", new[] { "TOP3000", "TOP500" } }, { "EUR", new[] { "TOP2500" } }, { "GLB", new[] { "TOP3000", "MINVOL1M" } }, { "TWN", new[] { "TOP500" } }
                } } },
                { "Delay", new VariableDefinition { type = "select", options = new[] { "1", "0" }, @default = "1" } },
                { "中性化方式", new VariableDefinition { type = "select", options = new[] { "NONE", "INDUSTRY", "COUNTRY" } } }
            } };
            WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "API", template = definition });
            var stored = store.Load().Single(w => w.name == "API").templates.Single(t => t.id == definition.id);
            Check(stored.variables["股票池"].depends_on == "地区" && stored.variables["股票池"].options_by_value["EUR"].SequenceEqual(new[] { "TOP2500" }), "API persists per-region universe options");
            var projection = store.Templates(store.Load()).Single(t => t.SourceId == definition.id);
            using (PromptComposer form = new PromptComposer("API", new List<PromptTemplate> { projection, new PromptTemplate { Name = "另一模板", Content = "{{任务}}" } }))
            {
                form.Show(); Application.DoEvents();
                var frames = (List<FlowInput>)typeof(PromptComposer).GetField("fieldFrames", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                Func<string, FlowSelect> select = name => frames.SelectMany(frame => frame.Controls.OfType<FlowSelect>()).Single(item => item.AccessibleName == name);
                var inputs = (Dictionary<string, TextBox>)typeof(PromptComposer).GetField("values", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                var preview = (TextBox)typeof(PromptComposer).GetField("preview", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                Func<bool> canOutput = () => (bool)typeof(PromptComposer).GetMethod("HasText", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(form, null);
                Check(!select("股票池").Enabled && select("股票池").Items.Count == 0 && select("股票池").Placeholder.Contains("地区"), "Universe waits for region even when it appears first in the template");
                Check(select("中性化方式").SelectedIndex == -1 && select("中性化方式").Enabled, "Neutralization is independent and has no implicit default");
                select("中性化方式").SelectedIndex = 2; select("Delay").SelectedIndex = 1;
                select("地区").Text = "USA";
                Check(select("股票池").Items.Cast<string>().SequenceEqual(new[] { "TOP3000", "TOP500" }) && select("股票池").SelectedIndex == -1, "USA shows only its own universes without selecting one");
                select("股票池").Text = "TOP500"; select("地区").Text = "TWN";
                Check(select("股票池").Text == "TOP500", "Region change preserves a universe that remains valid");
                select("地区").Text = "EUR";
                Check(select("股票池").Items.Cast<string>().SequenceEqual(new[] { "TOP2500" }) && select("股票池").Text == "" && inputs["股票池"].Text == "", "Region change clears an incompatible universe and hidden input");
                Check(!preview.Text.Contains("TOP500") && !canOutput(), "Cleared universe is removed from preview and blocks output");
                Check(select("中性化方式").Text == "COUNTRY" && select("中性化方式").Items.Count == 3 && select("Delay").Text == "0", "Region filtering never changes neutralization or Delay");
                select("股票池").Text = "TOP2500";
                Check(canOutput() && preview.Text.Contains("TOP2500"), "Valid region-universe pair can be rendered");
                inputs["股票池"].Text = "TOP3000";
                Check(!canOutput(), "A globally known but wrong-region universe is rejected before output");
                select("股票池").Text = "TOP2500";
                var list = (ListBox)typeof(PromptComposer).GetField("list", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                list.SelectedIndex = 1; list.SelectedIndex = 0;
                Check(select("地区").Text == "EUR" && select("股票池").Text == "TOP2500", "Regional dropdown drafts restore regardless of field order");
                Check(select("中性化方式").Text == "COUNTRY" && select("Delay").Text == "0", "Independent selector drafts survive template switches");
                select("股票池").DroppedDown = true; Application.DoEvents(); System.Threading.Thread.Sleep(150);
                using (Bitmap screenshot = new Bitmap(form.Width, form.Height))
                {
                    using (Graphics g = Graphics.FromImage(screenshot)) g.CopyFromScreen(form.Location, Point.Empty, screenshot.Size);
                    screenshot.Save(Path.Combine(output, "workflow-regional-universe.png"));
                }
                select("股票池").DroppedDown = false;
                select("地区").SelectedIndex = -1;
                Check(!select("股票池").Enabled && select("股票池").Items.Count == 0 && inputs["股票池"].Text == "", "Clearing region also clears and disables universe");
            }
            using (VariableEditor editor = new VariableEditor(definition))
            {
                editor.Show(); Application.DoEvents();
                var layout = editor.Controls.OfType<TableLayoutPanel>().Single();
                var variable = layout.Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == "变量");
                var group = layout.Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == "选项分组");
                var options = layout.Controls.OfType<FlowInput>().Single(item => item.Editor.Multiline).Editor;
                variable.Text = "股票池"; group.Text = "EUR";
                Check(group.Visible && options.Lines.SequenceEqual(new[] { "TOP2500" }), "Variable editor displays the chosen regional option group");
                options.Lines = new[] { "TOP2500", "TOP1200" }; group.Text = "USA"; group.Text = "EUR";
                Check(options.Lines.SequenceEqual(new[] { "TOP2500", "TOP1200" }), "Group switching retains edited regional options");
                Check(definition.variables["股票池"].options_by_value["EUR"].Length == 1, "Unsaved group edits never mutate the original template");
                variable.Text = "Delay"; variable.Text = "股票池";
                layout.Controls.OfType<FlowLayoutPanel>().SelectMany(panel=>panel.Controls.OfType<FlowButton>()).Single(button=>button.Text=="保存变量设置").PerformClick();
                Check(editor.DialogResult == DialogResult.OK && definition.variables["股票池"].options_by_value["EUR"].Contains("TOP1200") && definition.variables["股票池"].options.Contains("TOP1200"), "Saving group edits preserves the map and updates the union");
                Check(definition.variables["中性化方式"].depends_on == null && definition.variables["中性化方式"].options.Length == 3, "Editing universe groups preserves independent neutralization");
            }
            Action<Dictionary<string, VariableDefinition>, string> reject = (definitions, label) =>
            {
                string before = File.ReadAllText(store.UserPath); bool refused = false;
                try { WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "API", template = new PromptWorkflows.WorkflowTemplate { id = definition.id, variables = definitions } }); } catch (ArgumentException) { refused = true; }
                Check(refused && File.ReadAllText(store.UserPath) == before, label);
            };
            var invalid = stored.variables.ToDictionary(p => p.Key, p => p.Value.Clone()); invalid["股票池"].options_by_value.Remove("EUR"); reject(invalid, "Incomplete region maps cannot overwrite config");
            invalid = stored.variables.ToDictionary(p => p.Key, p => p.Value.Clone()); invalid["股票池"].options_by_value["EUR"] = new[] { "UNLISTED" }; reject(invalid, "Map values outside the union cannot overwrite config");
            invalid = stored.variables.ToDictionary(p => p.Key, p => p.Value.Clone()); invalid["股票池"].depends_on = "股票池"; reject(invalid, "Self dependencies cannot overwrite config");
            invalid = stored.variables.ToDictionary(p => p.Key, p => p.Value.Clone()); invalid["地区"].depends_on = "股票池"; reject(invalid, "Cyclic dependencies cannot overwrite config");
            invalid = stored.variables.ToDictionary(p => p.Key, p => p.Value.Clone()); invalid["股票池"].options_by_value["EUR"] = new string[0]; reject(invalid, "Empty regional option groups cannot overwrite config");
            WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.delete", workflow = "API", template_id = definition.id });
        }
        private static void RegionalDelay()
        {
            var template = new PromptTemplate { Name = "地区 Delay", Content = "{{地区}} / {{股票池}} / {{Delay}} / {{中性化方式}}", Variables = new Dictionary<string, VariableDefinition> {
                { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "GLB", "CHN" } } },
                { "股票池", new VariableDefinition { type = "select", options = new[] { "TOP3000", "TOP2000U" }, depends_on = "地区", options_by_value = new Dictionary<string, string[]> {
                    { "USA", new[] { "TOP3000" } }, { "GLB", new[] { "TOP3000" } }, { "CHN", new[] { "TOP2000U" } }
                } } },
                { "Delay", new VariableDefinition { type = "select", options = new[] { "1", "0" }, @default = "1", depends_on = "地区", options_by_value = new Dictionary<string, string[]> {
                    { "USA", new[] { "1", "0" } }, { "GLB", new[] { "1" } }, { "CHN", new[] { "0", "1" } }
                } } },
                { "中性化方式", new VariableDefinition { type = "select", options = new[] { "INDUSTRY", "COUNTRY" } } }
            } };
            using (PromptComposer form = new PromptComposer("THEMIS", new List<PromptTemplate> { template, new PromptTemplate { Name = "另一模板", Content = "{{任务}}" } }))
            {
                form.Show(); Application.DoEvents();
                var selects = (Dictionary<string, FlowSelect>)typeof(PromptComposer).GetField("selectors", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                var inputs = (Dictionary<string, TextBox>)typeof(PromptComposer).GetField("values", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                Check(!selects["Delay"].Enabled && selects["Delay"].Items.Count == 0, "Region-dependent Delay waits for region");
                selects["中性化方式"].Text = "COUNTRY"; selects["地区"].Text = "CHN";
                Check(selects["Delay"].Items.Cast<string>().SequenceEqual(new[] { "0", "1" }) && selects["Delay"].Text == "1", "Configured Delay default wins over the first regional option");
                Check(selects["股票池"].Text == "", "Defaultless universe is not auto-selected alongside Delay");
                selects["Delay"].Text = "0"; selects["地区"].Text = "USA";
                Check(selects["Delay"].Text == "0", "Supported explicit Delay survives a region change");
                selects["股票池"].Text = "TOP3000"; selects["地区"].Text = "GLB";
                Check(selects["Delay"].Items.Cast<string>().SequenceEqual(new[] { "1" }) && selects["Delay"].Text == "1" && inputs["Delay"].Text == "1", "Unsupported Delay 0 is replaced by default 1 in UI and rendered input");
                Check(selects["股票池"].Text == "TOP3000" && selects["中性化方式"].Text == "COUNTRY" && selects["中性化方式"].Items.Count == 2, "Delay filtering preserves valid universe and independent neutralization");
                inputs["Delay"].Text = "0";
                Check(!(bool)typeof(PromptComposer).GetMethod("HasText", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(form, null), "Wrong-region Delay is refused before output");
                selects["地区"].Text = "USA";
                Check(selects["Delay"].Text == "1", "Cleared Delay restores its default when a region is selected");
                selects["Delay"].Text = "0";
                var list = (ListBox)typeof(PromptComposer).GetField("list", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                list.SelectedIndex = 1; list.SelectedIndex = 0;
                Check(selects["Delay"].Text == "0" && selects["地区"].Text == "USA", "Supported Delay draft survives template switches");
                Check(selects["中性化方式"].Text == "COUNTRY", "Neutralization draft stays independent of Delay dependency");
            }
        }
        [STAThread]
        private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "store-tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                string bundled = Path.Combine(root, "defaults.json"), user = Path.Combine(root, "user", "workflows.json");
                string defaults = "[{\"name\":\"ARGUS\",\"directory\":\".\",\"include_promptdock\":false,\"templates\":[{\"name\":\"原模板\",\"content\":\"任务：{{任务}}\"}]}]";
                File.WriteAllText(bundled, defaults);
                WorkflowStore store = new WorkflowStore(user, bundled, root);
                var unsaved = store.Edit(); unsaved.Workflows.Clear();
                Check(!File.Exists(user) && store.Load().Count == 1, "Unsaved edits never change stored data");
                using (WorkflowManager manager = new WorkflowManager(store, "ARGUS", null))
                {
                    manager.Opacity = 0; manager.Show(); Application.DoEvents();
                    manager.AddWorkflow(); Box(manager, "workflowName").Text = "HERMES";
                    manager.AddTemplate(); Box(manager, "templateName").Text = "新增的中文提示词"; Box(manager, "content").Text = "请处理：{{需求}}\r\n保留大括号与中文。";
                    Check(manager.SaveAll(), "Manager saves newly added workflow and template");
                    var saved = store.Load();
                    Check(saved.Count == 2 && saved[1].name == "HERMES", "Added workflow persists");
                    Check(saved[1].templates[0].content.Contains("{{需求}}"), "Edited template content and variables persist");
                    Check(store.Templates(saved).Any(t => t.Tags.Contains("HERMES") && t.Content == saved[1].templates[0].content), "Community projection preserves the user's exact prompt body");
                    Box(manager, "templateName").Text = "修改后的模板"; Box(manager, "content").Text = "修改内容 {{第二变量}}";
                    Check(manager.SaveAll() && store.Load()[1].templates[0].name == "修改后的模板", "Manager modifies existing template");
                    Check(File.Exists(user + ".bak"), "Save keeps previous version backup");
                    manager.Opacity = 1; Application.DoEvents(); System.Threading.Thread.Sleep(100);
                    using (Bitmap screenshot = new Bitmap(manager.Width, manager.Height))
                    {
                        using (Graphics g = Graphics.FromImage(screenshot)) g.CopyFromScreen(manager.Location, Point.Empty, screenshot.Size);
                        screenshot.Save(Path.Combine(args[0], "workflow-manager.png"));
                    }
                    manager.Opacity = 0;
                    manager.DeleteTemplate(); Check(manager.SaveAll(), "Manager deletes template");
                    Check(store.Load()[1].templates.Length == 0, "Deleting final template remains empty after reload");
                    using (Form sphere = new Form { Size = new Size(88, 88), Opacity = 0 })
                    using (WorkflowWheel wheel = new WorkflowWheel(store.Load().Select(w => w.name), sphere)) Check(wheel.VisibleCount == 2, "Empty-template workflows remain available on wheel");
                    manager.DeleteWorkflow(); Check(manager.SaveAll() && store.Load().All(w => w.name != "HERMES"), "Manager deletes workflow");
                    Check(Directory.Exists(root), "Workflow deletion never deletes project directory");
                }
                Check(File.ReadAllText(bundled) == defaults, "Bundled defaults remain unchanged");
                var document = store.Edit();
                var shared = new List<PromptTemplate> { new PromptTemplate { Name = "共享模板", Content = "共享正文", SourceId = "12", Tags = new[] { "通用" } } };
                document.Workflows[0].include_promptdock = true;
                var imported = WorkflowStore.Effective(document.Workflows[0], document.Workflows, shared);
                Check(!imported.Any(t => t.id == "promptdock:12"), "External templates are never merged");
                document.Workflows[0].templates = imported.Where(t => t.id != "promptdock:12").ToArray();
                document.Workflows[0].include_promptdock = false; store.Save(document);
                Check(!WorkflowStore.Effective(store.Load()[0], store.Load(), shared).Any(t => t.id == "promptdock:12"), "Deleted imported template does not reappear");
                var stale = store.Edit(); var current = store.Edit(); current.Workflows[0].name = "NEWNAME"; store.Save(current);
                bool conflict = false; try { store.Save(stale); } catch (IOException) { conflict = true; }
                Check(conflict && store.Load()[0].name == "NEWNAME", "Concurrent changes are protected");
                var invalid = store.Edit(); invalid.Workflows[0].name = "非法/名称";
                bool rejected = false; try { store.Save(invalid); } catch (ArgumentException) { rejected = true; }
                Check(rejected && store.Load()[0].name == "NEWNAME", "Invalid workflow names never overwrite saved data");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "workflow.upsert", workflow = "API", data = new PromptWorkflows.WorkflowDefinition { name = "API", directory = root } });
                Check(store.Load().Any(w => w.name == "API"), "API creates workflow");
                var variable = new VariableDefinition { type = "select", options = new[] { "RA", "PPA" }, @default = "RA" };
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "API", template = new PromptWorkflows.WorkflowTemplate { id = "api-template", name = "API模板", content = "模式：{{模式}}", variables = new Dictionary<string, VariableDefinition> { { "模式", variable } } } });
                Check(store.Load().Single(w => w.name == "API").templates.Single().variables["模式"].options.Length == 2, "API persists choice variable metadata");
                using (PromptComposer form = new PromptComposer("API", store.Templates(store.Load()).Where(t => t.Tags.Contains("API")).ToList()))
                {
                    form.Opacity = 0; form.Show(); Application.DoEvents();
                    var frames = (List<FlowInput>)typeof(PromptComposer).GetField("fieldFrames", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                    FlowSelect choice = frames.Single().Controls.OfType<FlowSelect>().Single();
                    Check(choice.AccessibleRole == AccessibleRole.ComboBox && choice.Text == "RA", "Finite variable renders themed selector with default");
                    choice.SelectedIndex = 1;
                    var preview = (TextBox)typeof(PromptComposer).GetField("preview", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                    Check(preview.Text.Contains("模式：PPA"), "Dropdown selection updates final prompt");
                    frames.Single().Editor.Text = "INVALID";
                    bool canOutput = (bool)typeof(PromptComposer).GetMethod("HasText", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(form, null);
                    Check(!canOutput, "Out-of-set values are refused before output");
                }
                var marketTemplate = new PromptTemplate { Name = "独立市场选择", Content = "{{数据集}}，{{地区}} / {{股票池}}，Delay {{Delay}}，{{研究模式}}", Variables = new Dictionary<string, VariableDefinition> {
                    { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "EUR", "GLB" } } },
                    { "股票池", new VariableDefinition { type = "select", options = new[] { "TOP3000", "TOP2500", "MINVOL1M" } } },
                    { "Delay", new VariableDefinition { type = "select", options = new[] { "1", "0" }, @default = "1" } },
                    { "研究模式", variable }
                } };
                using (PromptComposer form = new PromptComposer("THEMIS", new List<PromptTemplate> { marketTemplate, new PromptTemplate { Name = "另一模板", Content = "{{任务}}" } }))
                {
                    form.Show(); Application.DoEvents();
                    var frames = (List<FlowInput>)typeof(PromptComposer).GetField("fieldFrames", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                    Func<string, FlowSelect> select = name => frames.SelectMany(frame => frame.Controls.OfType<FlowSelect>()).Single(item => item.AccessibleName == name);
                    Check(select("地区").SelectedIndex == -1 && select("股票池").SelectedIndex == -1, "Region and universe require explicit selection");
                    Check(select("Delay").Text == "1", "Delay retains configured default");
                    select("股票池").SelectedIndex = 1; select("Delay").SelectedIndex = 1; select("地区").SelectedIndex = 0;
                    Check(select("股票池").Text == "TOP2500" && select("股票池").Items.Count == 3 && select("Delay").Text == "0", "Changing region never links, resets, or filters other selectors");
                    select("地区").SelectedIndex = 2;
                    Check(select("股票池").Text == "TOP2500" && select("Delay").Text == "0", "Every selection remains independent");
                    select("研究模式").DroppedDown = true; Application.DoEvents();
                    Check(select("研究模式").DroppedDown, "Themed popup opens");
                    using (Bitmap screenshot = new Bitmap(form.Width, form.Height))
                    {
                        using (Graphics g = Graphics.FromImage(screenshot)) g.CopyFromScreen(form.Location, Point.Empty, screenshot.Size);
                        screenshot.Save(Path.Combine(args[0], "workflow-dropdown-open.png"));
                    }
                    select("研究模式").DroppedDown = false; Application.DoEvents();
                    Check(!select("研究模式").DroppedDown && select("研究模式").Text == "RA", "Dismissing popup does not alter selection");
                    Check(select("研究模式").AccessibilityObject.Value == "RA" && select("研究模式").AccessibilityObject.Role == AccessibleRole.ComboBox, "Selector exposes its role and current value to accessibility tools");
                    select("研究模式").AccessibilityObject.DoDefaultAction(); Application.DoEvents();
                    Check(select("研究模式").DroppedDown, "Accessibility default action opens popup");
                    var optionsList = (ListBox)typeof(FlowSelect).GetField("choices", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(select("研究模式"));
                    optionsList.SelectedIndex = 1;
                    typeof(ListBox).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(optionsList, new object[] { new KeyEventArgs(Keys.Escape) });
                    Check(!select("研究模式").DroppedDown && select("研究模式").Text == "RA" && form.Visible, "Escape cancels highlighted option without closing composer");
                    var picker = select("地区");
                    typeof(FlowSelect).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(picker, new object[] { new KeyEventArgs(Keys.Home) });
                    Check(picker.Text == "USA", "Keyboard Home selects first option");
                    typeof(FlowSelect).GetMethod("OnKeyDown", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(picker, new object[] { new KeyEventArgs(Keys.End) });
                    Check(picker.Text == "GLB", "Keyboard End selects last option");
                    var list = (ListBox)typeof(PromptComposer).GetField("list", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                    list.SelectedIndex = 1; list.SelectedIndex = 0;
                    Check(select("地区").Text == "GLB" && select("股票池").Text == "TOP2500" && select("Delay").Text == "0", "Template switching restores independent dropdown drafts");
                    select("股票池").DroppedDown = true; Application.DoEvents();
                    form.Size = form.MinimumSize; form.PerformLayout();
                    select("股票池").DroppedDown = false;
                    Application.DoEvents(); System.Threading.Thread.Sleep(150); Application.DoEvents();
                    var fieldPanel = (Panel)typeof(PromptComposer).GetField("fields", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form);
                    Check(!fieldPanel.HorizontalScroll.Visible, "Independent selectors fit minimum composer width without horizontal scrolling");
                    using (Bitmap screenshot = new Bitmap(form.Width, form.Height))
                    {
                        using (Graphics g = Graphics.FromImage(screenshot)) g.CopyFromScreen(form.Location, Point.Empty, screenshot.Size);
                        screenshot.Save(Path.Combine(args[0], "workflow-dropdown-small.png"));
                    }
                }
                using (VariableEditor editor = new VariableEditor(new PromptWorkflows.WorkflowTemplate { name = "下拉变量", content = "{{模式}}", variables = new Dictionary<string, VariableDefinition> { { "模式", variable } } }))
                {
                    editor.StartPosition = FormStartPosition.CenterScreen; editor.Show(); Application.DoEvents(); System.Threading.Thread.Sleep(200);
                    Check(editor.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<FlowSelect>().Count(item => item.Visible) == 2, "Variable editor shares themed selectors");
                    using (Bitmap screenshot = new Bitmap(editor.Width, editor.Height))
                    {
                        using (Graphics g = Graphics.FromImage(screenshot)) g.CopyFromScreen(editor.Location, Point.Empty, screenshot.Size);
                        screenshot.Save(Path.Combine(args[0], "workflow-variable-editor.png"));
                    }
                }
                RegionalChoices(store, args[0]);
                RegionalDelay();
                string unchanged = File.ReadAllText(user);
                bool badChoice = false;
                try { WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "API", template = new PromptWorkflows.WorkflowTemplate { id = "api-template", variables = new Dictionary<string, VariableDefinition> { { "模式", new VariableDefinition { type = "select", options = new[] { "RA" }, @default = "PPA" } } } } }); } catch (ArgumentException) { badChoice = true; }
                Check(badChoice && File.ReadAllText(user) == unchanged, "Invalid choice defaults never change config");
                bool badRevision = false; try { WorkflowApi.Execute(store, new WorkflowApi.Request { action = "workflow.delete", workflow = "API", if_revision = "outdated" }); } catch (IOException) { badRevision = true; }
                Check(badRevision, "API detects stale revisions");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "API", template = new PromptWorkflows.WorkflowTemplate { id = "api-template", name = "已改名" } });
                Check(store.Load().Single(w => w.name == "API").templates.Single().name == "已改名", "API updates template without replacing content");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.delete", workflow = "API", template_id = "api-template" });
                Check(store.Load().Single(w => w.name == "API").templates.Length == 0, "API deletes template");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "workflow.delete", workflow = "API" });
                Check(store.Load().All(w => w.name != "API"), "API deletes workflow");
                var empty = store.Edit(); empty.Workflows.Clear(); store.Save(empty);
                Check(store.Load().Count == 0, "Deleting every workflow does not restore defaults");
                Console.WriteLine("PASS: " + checks + " workflow management checks; all persistence used isolated fixtures."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
