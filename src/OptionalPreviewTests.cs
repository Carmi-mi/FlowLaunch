using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BrainResearchDock
{
    internal static class OptionalPreviewTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
        private static object Call(object target, string name, params object[] args) { return target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, args); }
        private static Dictionary<string, VariableDefinition> Definitions()
        {
            return new Dictionary<string, VariableDefinition> {
                { "中性化方式", new VariableDefinition { type = "select", options = new[] { "NONE", "INDUSTRY" }, optional = true } },
                { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "EUR" }, @default = "USA" } }
            };
        }
        private static void RenderingChecks()
        {
            var vars = new Dictionary<string, string> { { "数据集", "示例数据集，保留标点\n第二行" }, { "中性化方式", "" }, { "地区", "USA" } };
            var definitions = Definitions();
            Func<string, string> expand = source => PromptComposer.Expand(source, vars, "", DateTime.Now, definitions);
            Check(expand("研究 {{数据集}}\n中性化：{{中性化方式}}") == "研究 " + vars["数据集"], "Blank optional field removes its entire labeled line before substituting multiline inputs");
            Check(expand("地区 {{地区}}，中性化 {{中性化方式}}。") == "地区 USA。", "Omitting final inline field preserves sentence punctuation");
            Check(expand("中性化 {{中性化方式}}，地区 {{地区}}") == "地区 USA", "Omitting first inline field leaves no leading delimiter");
            Check(expand("地区 {{地区}}，中性化 {{中性化方式}}，任务保留。") == "地区 USA，任务保留。", "Omitting middle inline field keeps adjacent fields");
            Check(expand("中性化：{{中性化方式}}，\n地区 {{地区}}") == "地区 USA", "Empty optional line with trailing delimiter is removed");
            vars["中性化方式"] = "NONE";
            Check(expand("中性化：{{中性化方式}}") == "中性化：NONE", "Explicit NONE is a real choice rather than an omitted value");
            vars["中性化方式"] = "INDUSTRY";
            Check(expand("中性化：{{中性化方式}}") == "中性化：INDUSTRY", "Selected optional value remains in preview");
            vars["中性化方式"] = "";
            Check(expand("{{地区}} / {{中性化方式}}") == "USA / ", "Ambiguous mixed fields never erase a required value");
            Check(definitions["中性化方式"].Clone().optional, "Cloning retains optional metadata");
            var inherited = SharedVariables.Resolve("{{中性化方式}}", null, definitions);
            Check(inherited["中性化方式"].optional, "Same-name templates inherit optional metadata");
            var local = new Dictionary<string, VariableDefinition> { { "中性化方式", new VariableDefinition { type = "select", options = new[] { "NONE" } } } };
            Check(!SharedVariables.Resolve("{{中性化方式}}", local, definitions)["中性化方式"].optional, "Explicit local required definition overrides shared optional rule");
            var workflows = new[] { new PromptWorkflows.WorkflowDefinition { templates = new[] {
                new PromptWorkflows.WorkflowTemplate { content = "{{中性化方式}}", variables = new Dictionary<string, VariableDefinition> { { "中性化方式", definitions["中性化方式"].Clone() } } },
                new PromptWorkflows.WorkflowTemplate { content = "{{中性化方式}}", variables = new Dictionary<string, VariableDefinition> { { "中性化方式", new VariableDefinition { type = "select", options = new[] { "NONE", "INDUSTRY" } } } } }
            } } };
            Check(SharedVariables.ImportLegacy(workflows).Count == 0, "Legacy import does not merge conflicting optional and required definitions");
        }
        private static void EditorRoundTrip(PromptComposer form, bool accept, string text)
        {
            bool opened = false; Exception failure = null;
            using (var timer = new Timer { Interval = 70 })
            {
                timer.Tick += delegate
                {
                    var expanded = Application.OpenForms.OfType<PreviewEditor>().FirstOrDefault();
                    if (expanded == null) return;
                    timer.Stop(); opened = true;
                    try
                    {
                        var compact = Field<TextBox>(form, "preview"); var editor = Field<TextBox>(expanded, "editor");
                        Check(!expanded.TopMost && expanded.Width > compact.Width && expanded.Height > compact.Height * 2, "Expanded preview is a large ordinary window");
                        Check(editor.Multiline && editor.AcceptsReturn && editor.AcceptsTab && !editor.ReadOnly, "Expanded text supports multiline editing");
                        editor.Text = text;
                    }
                    catch (Exception e) { failure = e; }
                    expanded.DialogResult = accept && failure == null ? DialogResult.OK : DialogResult.Cancel; expanded.Close();
                };
                timer.Start();
                typeof(Control).GetMethod("OnMouseClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(Field<TextBox>(form, "preview"), new object[] { new MouseEventArgs(MouseButtons.Left, 1, 20, 20, 0) });
            }
            if (failure != null) throw failure;
            Check(opened, "Clicking the compact preview opens its editor");
        }
        private static void UiChecks(string root)
        {
            var definition = Definitions();
            var first = new PromptTemplate { Name = "示例", SourceId = "first", Content = "任务：{{任务}}\n地区：{{地区}}\n中性化：{{中性化方式}}", Variables = definition };
            var presets = new FillingPresetStore(Path.Combine(root, "presets.json"));
            using (var form = new PromptComposer("EXAMPLE", new List<PromptTemplate> { first, new PromptTemplate { Name = "其他", SourceId = "second", Content = "其他正文" } }, ".", presets))
            {
                form.Show(); Application.DoEvents();
                var inputs = Field<Dictionary<string, TextBox>>(form, "values"); var choices = Field<Dictionary<string, JanusSelect>>(form, "selectors"); var preview = Field<TextBox>(form, "preview");
                inputs["任务"].Text = "整理公开资料";
                Check(choices["中性化方式"].Items.Count == 3 && choices["中性化方式"].SelectedIndex == 0 && choices["中性化方式"].Text == "", "Optional dropdown exposes an explicit blank selection without a fake business value");
                Check(!preview.Text.Contains("中性化") && (bool)Call(form, "HasText"), "Blank optional choice is omitted and does not block output");
                choices["中性化方式"].Text = "INDUSTRY";
                Check(preview.Text.Contains("中性化：INDUSTRY"), "Choosing optional value restores the corresponding line");
                choices["中性化方式"].Text = "";
                Check(!preview.Text.Contains("中性化") && inputs["中性化方式"].Text == "", "Clearing selection removes the line and stores an actual empty value");
                choices["地区"].Text = "";
                Check(!(bool)Call(form, "HasText"), "Required dropdown still blocks empty output");
                choices["地区"].Text = "EUR";
                var saved = form.SaveFillingPreset(); choices["中性化方式"].Text = "NONE"; form.ApplyFillingPreset(saved.id);
                Check(inputs["中性化方式"].Text == "" && !preview.Text.Contains("中性化"), "Applying optional blank preset does not reinstate a value");
                Check(!saved.name.Contains("不指定") && saved.values["中性化方式"] == "", "Preset names and stored values exclude the blank display label");
                Check(Field<List<Label>>(form, "fieldLabels").Any(label => label.Text == "中性化方式（选填）"), "Optional field is identified in the UI");
                Check(preview.ReadOnly, "Compact preview remains a compact display surface");
                var bounds = preview.Bounds;
                string edited = "手动修改第一行\r\n第二行保留 {{大括号}} 和 \"引号\"";
                EditorRoundTrip(form, true, edited);
                Check(preview.Text == edited && preview.Bounds == bounds, "Confirming expanded editor updates the original preview without changing compact layout");
                EditorRoundTrip(form, false, "应当丢弃");
                Check(preview.Text == edited, "Canceling editor preserves the existing preview");
                var list = Field<ListBox>(form, "list"); list.SelectedIndex = 1; list.SelectedIndex = 0;
                Check(preview.Text == edited && Field<Dictionary<string, TextBox>>(form, "values")["中性化方式"].Text == "", "Switching templates retains manual preview and blank optional draft");
            }
            using (var editor = new PreviewEditor("正文"))
            {
                editor.Show(); Application.DoEvents();
                typeof(Form).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(editor, new object[] { new KeyEventArgs(Keys.Control | Keys.Enter) });
                Check(editor.DialogResult == DialogResult.OK, "Ctrl+Enter confirms the large editor");
            }
            var withDefault = Definitions(); withDefault["中性化方式"].@default = "NONE";
            first.Variables = withDefault;
            using (var form = new PromptComposer("EXAMPLE", new List<PromptTemplate> { first }, ".", presets))
            {
                Field<Dictionary<string, JanusSelect>>(form, "selectors")["中性化方式"].Text = "";
                form.ApplyFillingPreset(presets.List("EXAMPLE", "first").Single().id);
                Check(Field<Dictionary<string, TextBox>>(form, "values")["中性化方式"].Text == "", "An explicitly blank preset overrides an optional default");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "optional-preview-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                RenderingChecks(); UiChecks(root);
                Console.WriteLine("PASS: " + checks + " optional-variable and expanded-preview checks; isolated files, no clipboard writes or Agent delivery."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
