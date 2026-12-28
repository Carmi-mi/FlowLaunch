using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class SharedVariableTests
    {
        private static int checks;
        private static void Check(bool result, string label) { if (!result) throw new Exception(label); checks++; }
        private static VariableDefinition Select(params string[] options) { return new VariableDefinition { type = "select", options = options }; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
        private static Dictionary<string, VariableDefinition> Definitions()
        {
            return new Dictionary<string, VariableDefinition> {
                { "地区", Select("USA", "EUR", "GLB") },
                { "股票池", new VariableDefinition { type = "select", options = new[] { "TOP3000", "TOP2500" }, depends_on = "地区", options_by_value = new Dictionary<string, string[]> { { "USA", new[] { "TOP3000" } }, { "EUR", new[] { "TOP2500" } }, { "GLB", new[] { "TOP3000" } } } } },
                { "Delay", new VariableDefinition { type = "select", options = new[] { "1", "0" }, @default = "1", depends_on = "地区", options_by_value = new Dictionary<string, string[]> { { "USA", new[] { "1", "0" } }, { "EUR", new[] { "1", "0" } }, { "GLB", new[] { "1" } } } } },
                { "中性化方式", Select("INDUSTRY", "COUNTRY") },
                { "研究模式", new VariableDefinition { type = "select", options = new[] { "RA", "PPA" }, @default = "RA" } }
            };
        }
        private static void EditorChecks()
        {
            var shared = Definitions();
            var template = new PromptWorkflows.WorkflowTemplate { name = "新变量", content = "{{自定义阶段}}" };
            using (var editor = new VariableEditor(template, shared))
            {
                editor.Show(); Application.DoEvents();
                var layout = editor.Controls.OfType<TableLayoutPanel>().Single();
                var kind = layout.Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == "变量类型");
                kind.SelectedIndex = 2;
                layout.Controls.OfType<FlowInput>().Single(item => item.Editor.Multiline).Editor.Lines = new[] { "发现", "验证" };
                layout.Controls.OfType<FlowInput>().Single(item => !item.Editor.Multiline).Editor.Text = "验证";
                layout.Controls.OfType<FlowLayoutPanel>().SelectMany(panel=>panel.Controls.OfType<FlowButton>()).Single(button=>button.Text=="保存变量设置").PerformClick();
                Check(editor.DialogResult == DialogResult.OK && shared["自定义阶段"].options.SequenceEqual(new[] { "发现", "验证" }) && !template.variables.ContainsKey("自定义阶段"), "Editor publishes a generic shared dropdown without a local copy");
            }
            Check(SharedVariables.Resolve("{{自定义阶段}}", null, shared)["自定义阶段"].@default == "验证", "Another template inherits a user-created shared variable");
            string before = new JavaScriptSerializer().Serialize(shared);
            using (var editor = new VariableEditor(template, shared))
            {
                editor.Show(); Application.DoEvents();
                var layout = editor.Controls.OfType<TableLayoutPanel>().Single();
                Check(layout.Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == "变量类型").SelectedIndex == 2, "Editor identifies inherited shared definitions");
                layout.Controls.OfType<FlowInput>().Single(item => item.Editor.Multiline).Editor.Text = "未保存";
                editor.Close();
            }
            Check(new JavaScriptSerializer().Serialize(shared) == before, "Canceling shared edits never changes the registry");
            using (var editor = new VariableEditor(template, shared))
            {
                editor.Show(); Application.DoEvents();
                var layout = editor.Controls.OfType<TableLayoutPanel>().Single();
                layout.Controls.OfType<FlowInput>().Single(item => item.Editor.Multiline).Editor.Lines = new[] { "准备", "复核" };
                layout.Controls.OfType<FlowInput>().Single(item => !item.Editor.Multiline).Editor.Text = "复核";
                layout.Controls.OfType<FlowLayoutPanel>().SelectMany(panel=>panel.Controls.OfType<FlowButton>()).Single(button=>button.Text=="保存变量设置").PerformClick();
            }
            Check(SharedVariables.Resolve("{{自定义阶段}}", null, shared)["自定义阶段"].options.SequenceEqual(new[] { "准备", "复核" }), "Editing a shared rule changes the values inherited by other templates");
            using (var editor = new VariableEditor(template, shared))
            {
                editor.Show(); Application.DoEvents();
                var layout = editor.Controls.OfType<TableLayoutPanel>().Single();
                layout.Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == "变量类型").SelectedIndex = 1;
                layout.Controls.OfType<FlowInput>().Single(item => item.Editor.Multiline).Editor.Text = "私有";
                layout.Controls.OfType<FlowInput>().Single(item => !item.Editor.Multiline).Editor.Text = "私有";
                layout.Controls.OfType<FlowLayoutPanel>().SelectMany(panel=>panel.Controls.OfType<FlowButton>()).Single(button=>button.Text=="保存变量设置").PerformClick();
            }
            Check(SharedVariables.Resolve(template.content, template.variables, shared)["自定义阶段"].options.Single() == "私有" && shared["自定义阶段"].options.Length == 2, "Template-only dropdown overrides shared values without changing them");
            using (var editor = new VariableEditor(template, shared))
            {
                editor.Show(); Application.DoEvents();
                var layout = editor.Controls.OfType<TableLayoutPanel>().Single();
                layout.Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == "变量类型").SelectedIndex = 2;
                layout.Controls.OfType<FlowLayoutPanel>().SelectMany(panel=>panel.Controls.OfType<FlowButton>()).Single(button=>button.Text=="保存变量设置").PerformClick();
            }
            Check(!template.variables.ContainsKey("自定义阶段") && SharedVariables.Resolve(template.content, template.variables, shared)["自定义阶段"].@default == "复核", "Choosing shared again removes the local override");
        }
        [STAThread]
        private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "shared-fixtures-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                string bundled = Path.Combine(root, "legacy.json"), user = Path.Combine(root, "user.json");
                var originals = new[] {
                    new PromptWorkflows.WorkflowDefinition { name = "FIRST", directory = ".", templates = new[] { new PromptWorkflows.WorkflowTemplate { id = "start", name = "已有", content = "{{地区}}/{{股票池}}/{{Delay}}/{{中性化方式}}/{{研究模式}}", variables = Definitions() } } },
                    new PromptWorkflows.WorkflowDefinition { name = "SECOND", directory = ".", templates = new[] { new PromptWorkflows.WorkflowTemplate { id = "new", name = "无定义的新模板", content = "{{股票池}}/{{Delay}}/{{地区}}/{{中性化方式}}" } } }
                };
                var json = new JavaScriptSerializer(); string legacy = json.Serialize(originals); File.WriteAllText(bundled, legacy);
                var store = new WorkflowStore(user, bundled, root); var document = store.Edit();
                Check(document.SharedVariables.Count == 5 && document.Workflows[0].templates[0].variables.Count == 0, "Legacy dropdowns are extracted once as reusable shared rules");
                Check(!File.Exists(user) && File.ReadAllText(bundled) == legacy, "Reading legacy settings never writes or changes defaults");
                var projected = store.Templates(document.Workflows);
                Check(projected[1].Variables.Count == 4 && projected[1].Variables["Delay"].@default == "1", "Same-name placeholders inherit selects and defaults without template definitions");
                Check(projected[1].Variables["中性化方式"].depends_on == null && projected[1].Variables["股票池"].depends_on == "地区", "Inherited variables retain their intended dependency policies");
                projected[1].Variables["地区"].options[0] = "CHANGED";
                Check(document.SharedVariables["地区"].options[0] == "USA", "Resolved variables are detached from shared rules");
                var standalone = SharedVariables.Resolve("{{股票池}} {{Delay}} {{date}}", null, document.SharedVariables);
                Check(standalone["股票池"].depends_on == null && standalone["股票池"].options.Length == 2 && standalone["Delay"].@default == "1" && !standalone.ContainsKey("date"), "Missing parent uses the full option union and excludes built-ins");
                var subset = SharedVariables.Resolve("{{地区}} {{股票池}} {{Delay}}", new Dictionary<string, VariableDefinition> { { "地区", Select("EUR") } }, document.SharedVariables);
                Check(subset["股票池"].options.Single() == "TOP2500" && subset["股票池"].options_by_value.Count == 1, "Shared dependent options adapt to a template's explicit parent subset");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.upsert", variable = "自定义阶段", definition = Select("发现", "验证") });
                Check(File.ReadAllText(user).TrimStart().StartsWith("{") && store.Edit().SharedVariables.Count == 6 && File.ReadAllText(bundled) == legacy, "Shared registry persists atomically in versioned settings while preserving bundled defaults");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "SECOND", template = new PromptWorkflows.WorkflowTemplate { id = "generic", name = "通用", content = "{{自定义阶段}} {{地区}}" } });
                var generic = store.Templates(store.Load()).Single(item => item.SourceId == "generic");
                Check(generic.Variables["自定义阶段"].options.SequenceEqual(new[] { "发现", "验证" }), "API-created template automatically reuses arbitrary shared variables");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.upsert", variable = "自定义阶段", definition = Select("准备", "复核") });
                Check(store.Templates(store.Load()).Single(item => item.SourceId == "generic").Variables["自定义阶段"].options[0] == "准备", "One registry update propagates to inheriting templates after reload");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.upsert", workflow = "SECOND", template = new PromptWorkflows.WorkflowTemplate { id = "generic", variables = new Dictionary<string, VariableDefinition> { { "自定义阶段", Select("仅本模板") } } } });
                Check(store.Templates(store.Load()).Single(item => item.SourceId == "generic").Variables["自定义阶段"].options.Single() == "仅本模板", "Explicit API variable definitions remain local overrides");
                Check(json.Serialize(WorkflowApi.Execute(store, new WorkflowApi.Request { action = "template.resolve", workflow = "SECOND", template_id = "new" })).Contains("options_by_value"), "Resolve API exposes effective inherited definitions");
                string before = File.ReadAllText(user); bool inUse = false, invalid = false, builtin = false;
                try { WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.delete", variable = "地区" }); } catch (ArgumentException) { inUse = true; }
                try { WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.upsert", variable = "研究模式", definition = Select("RA", "RA") }); } catch (ArgumentException) { invalid = true; }
                try { WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.upsert", variable = "date", definition = Select("bad") }); } catch (ArgumentException) { builtin = true; }
                Check(inUse && invalid && builtin && File.ReadAllText(user) == before, "Invalid shared edits and deletion of used rules preserve settings");
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.upsert", variable = "可删除", definition = Select("A") });
                WorkflowApi.Execute(store, new WorkflowApi.Request { action = "variable.delete", variable = "可删除" });
                Check(!store.Edit().SharedVariables.ContainsKey("可删除"), "Unused shared rules can be removed");
                var stale = store.Edit(); var newer = store.Edit(); newer.SharedVariables["自定义阶段"] = Select("新版本"); store.Save(newer);
                bool conflict = false; try { store.Save(stale); } catch (IOException) { conflict = true; }
                Check(conflict && store.Edit().SharedVariables["自定义阶段"].options.Single() == "新版本", "Shared changes participate in the same revision conflict protection");
                var locals = new[] {
                    new PromptWorkflows.WorkflowDefinition { templates = new[] { new PromptWorkflows.WorkflowTemplate { content = "{{颜色}}", variables = new Dictionary<string, VariableDefinition> { { "颜色", Select("红") } } } } },
                    new PromptWorkflows.WorkflowDefinition { templates = new[] { new PromptWorkflows.WorkflowTemplate { content = "{{颜色}}", variables = new Dictionary<string, VariableDefinition> { { "颜色", Select("蓝") } } } } }
                };
                Check(!SharedVariables.ImportLegacy(locals).ContainsKey("颜色") && locals[0].templates[0].variables["颜色"].options.Single() == "红", "Conflicting legacy definitions remain local instead of being guessed or merged");
                using (var form = new PromptComposer("SECOND", store.Templates(store.Load()).Where(item => item.SourceId == "new").ToList(), null, new FillingPresetStore(Path.Combine(root, "presets.json"))))
                {
                    form.Show(); Application.DoEvents(); var selects = Field<Dictionary<string, FlowSelect>>(form, "selectors");
                    Check(selects.Count == 4 && !selects["股票池"].Enabled, "Inherited placeholders render actual dropdown controls and wait for region");
                    selects["中性化方式"].Text = "COUNTRY"; selects["地区"].Text = "USA"; selects["Delay"].Text = "0"; selects["地区"].Text = "GLB";
                    Check(selects["Delay"].Text == "1" && selects["股票池"].Items.Cast<string>().SequenceEqual(new[] { "TOP3000" }) && selects["中性化方式"].Text == "COUNTRY", "Cross-template shared UI enforces region filtering and independent neutralization");
                }
                EditorChecks();
                Console.WriteLine("PASS: " + checks + " shared-variable checks; all persistence used isolated fixtures; no research or delivery."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
