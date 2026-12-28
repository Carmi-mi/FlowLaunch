using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class VariableEditorTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        private static PromptWorkflows.WorkflowTemplate Template()
        {
            return new PromptWorkflows.WorkflowTemplate { name = "变量编辑示例", content = "{{地区}} / {{股票池}}\n{{说明}}", variables = new Dictionary<string, VariableDefinition> {
                { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "EUR" } } },
                { "股票池", new VariableDefinition { type = "select", options = new[] { "TOP3000", "TOP500", "TOP2500" }, @default = "TOP3000", depends_on = "地区", options_by_value = new Dictionary<string, string[]> { { "USA", new[] { "TOP3000", "TOP500" } }, { "EUR", new[] { "TOP2500" } } } } },
                { "说明", new VariableDefinition { type = "text", @default = "第一行说明\r\n第二行说明" } }
            } };
        }
        private static TableLayoutPanel Layout(VariableEditor editor) { return editor.Controls.OfType<TableLayoutPanel>().Single(); }
        private static FlowSelect Choice(VariableEditor editor, string name) { return Layout(editor).Controls.OfType<FlowSelect>().Single(item => item.AccessibleName == name); }
        private static FlowInput Input(VariableEditor editor, string name) { return Layout(editor).Controls.OfType<FlowInput>().Single(item => item.Editor.AccessibleName == name); }
        private static void Screenshot(Form form, string path)
        {
            form.PerformLayout(); Application.DoEvents();
            using (var image = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size)); image.Save(path); }
        }
        private static void Probe(string root)
        {
            using (var editor = new VariableEditor(Template()))
            {
                editor.Show(); Choice(editor, "变量").Text = "股票池"; Application.DoEvents();
                var inputs = Layout(editor).Controls.OfType<FlowInput>().ToArray();
                var options = inputs.Single(item => item.Editor.Multiline).Editor;
                var initial = inputs.Single(item => !item.Editor.Multiline).Editor;
                Console.WriteLine("Existing grouped options textbox height: " + options.Height);
                Screenshot(editor, Path.Combine(root, "variable-editor-before.png"));
                options.Lines = new[] { "TOP3000", "TOP1000" }; initial.Text = "TOP1000";
                Layout(editor).Controls.OfType<CheckBox>().Single().Checked = true;
                Choice(editor, "变量类型").SelectedIndex = 0; Choice(editor, "变量类型").SelectedIndex = 1;
                Console.WriteLine("Existing mode toggle loses options/default/optional: " + (!options.Lines.Contains("TOP1000")) + "/" + (initial.Text != "TOP1000") + "/" + !Layout(editor).Controls.OfType<CheckBox>().Single().Checked);
                Choice(editor, "变量").Text = "说明";
                Console.WriteLine("Existing free-text default supports multiline: " + initial.Multiline);
            }
        }
        private static void ExpandedInput(FlowInput input, bool accept, string text)
        {
            var root=InlinePages.Root(input);
            if(root!=null){
                input.Controls.OfType<FlowButton>().Single().PerformClick();var page=root.ActiveInlinePage as PreviewEditor;
                Check(page!=null && !page.TopLevel && page.TopLevelControl==root,"Input expansion uses the existing root window");
                Descendants(page).OfType<TextBox>().Single(item=>item.AccessibleName=="完整提示词编辑区").Text=text;
                root.CloseInlinePage(accept?DialogResult.OK:DialogResult.Cancel);
                Check(root.ActiveInlinePage==null,"Input expansion returns to its original page");return;
            }
            bool seen = false; Exception error = null;
            using (var timer = new Timer { Interval = 70 })
            {
                timer.Tick += delegate
                {
                    var dialog = Application.OpenForms.OfType<PreviewEditor>().FirstOrDefault();
                    if (dialog == null) return;
                    timer.Stop(); seen = true;
                    try
                    {
                        Check(!dialog.TopMost && dialog.Height > input.Height, "Expanded input uses a large ordinary window");
                        var field = Descendants(dialog).OfType<TextBox>().Single(item => item.AccessibleName == "完整提示词编辑区"); field.Text = text;
                    }
                    catch (Exception e) { error = e; }
                    dialog.DialogResult = accept && error == null ? DialogResult.OK : DialogResult.Cancel; dialog.Close();
                };
                timer.Start(); input.Controls.OfType<FlowButton>().Single().PerformClick();
            }
            if (error != null) throw error;
            Check(seen, "Input expansion button opens an editor");
        }
        private static void Run(string root)
        {
            var template = Template();
            using (var editor = new VariableEditor(template))
            {
                editor.Show(); Choice(editor, "变量").Text = "股票池"; Application.DoEvents();
                var options = Input(editor, "可选值").Editor; var initial = Input(editor, "默认值").Editor;
                Check(options.Height >= FlowTheme.P(140), "Grouped dropdown options retain a useful multiline editing area");
                Check(!options.WordWrap && options.AcceptsReturn, "Each option stays on its own logical line while editing");
                options.Lines = new[] { "TOP3000", "TOP1000" }; initial.Text = "TOP1000"; Layout(editor).Controls.OfType<CheckBox>().Single().Checked = true;
                Choice(editor, "变量类型").SelectedIndex = 0; Choice(editor, "变量类型").SelectedIndex = 1;
                Check(options.Lines.SequenceEqual(new[] { "TOP3000", "TOP1000" }) && initial.Text == "TOP1000", "Switching modes restores edited grouped options and default");
                Check(Layout(editor).Controls.OfType<CheckBox>().Single().Checked, "Switching modes retains optional checkbox draft");
                Choice(editor, "选项分组").Text = "EUR"; options.Lines = new[] { "TOP2500", "TOP1200" };
                Choice(editor, "选项分组").Text = "USA";
                Check(options.Lines.Contains("TOP1000"), "Switching groups retains earlier group edits");
                ExpandedInput(Input(editor, "可选值"), true, "TOP3000\r\nTOP1000\r\nTOP200");
                Check(options.Lines.Length == 3 && options.Lines.Contains("TOP200"), "Confirmed expanded options return to the correct group");
                ExpandedInput(Input(editor, "可选值"), false, "不应保存");
                Check(options.Lines.Contains("TOP200"), "Canceling expansion preserves current options");
                Screenshot(editor, Path.Combine(root, "variable-editor-after.png"));
                Choice(editor, "变量").Text = "说明"; Application.DoEvents();
                Check(initial.Multiline && initial.AcceptsReturn && initial.Height >= FlowTheme.P(200), "Free-text defaults get a multiline editor instead of a small single line");
                Check(!Input(editor, "可选值").Visible, "Free-text mode does not waste space on disabled select options");
                string text = "第一行\r\n第二行：保留 {{字面变量}} 和 \"引号\"";
                ExpandedInput(Input(editor, "默认值"), true, text);
                Check(initial.Text == text, "Expanded default editing preserves newlines, quotes and literal braces");
                Screenshot(editor, Path.Combine(root, "variable-default-after.png"));
                Choice(editor, "变量").Text = "股票池"; Choice(editor, "变量").Text = "说明";
                Check(initial.Text == text, "Switching variables preserves the edited multiline default");
                Layout(editor).Controls.OfType<FlowLayoutPanel>().SelectMany(panel=>panel.Controls.OfType<FlowButton>()).Single(button=>button.Text=="保存变量设置").PerformClick();
                Check(editor.DialogResult == DialogResult.OK && template.variables["说明"].@default == text, "Saving retains multiline defaults");
            }
            var pool = template.variables["股票池"];
            Check(pool.options_by_value["USA"].Contains("TOP200") && pool.options_by_value["EUR"].Contains("TOP1200") && pool.options.Length == 5, "Saving retains all group edits and recomputes their union");
            Check(pool.optional && pool.@default == "TOP1000", "Saving preserves optional metadata and edited default");
            var shared = new Dictionary<string, VariableDefinition> { { "阶段", new VariableDefinition { type = "select", options = new[] { "准备", "复核" } } } };
            var local = new PromptWorkflows.WorkflowTemplate { name = "作用域", content = "{{阶段}}", variables = new Dictionary<string, VariableDefinition> { { "阶段", new VariableDefinition { type = "select", options = new[] { "本地" } } } } };
            using (var editor = new VariableEditor(local, shared))
            {
                editor.Show(); Input(editor, "可选值").Editor.Text = "本地修改";
                Choice(editor, "变量类型").SelectedIndex = 2;
                Check(Input(editor, "可选值").Editor.Lines.SequenceEqual(new[] { "准备", "复核" }), "Entering shared mode loads shared choices rather than overwriting them");
                Input(editor, "可选值").Editor.Text = "共享草稿";
                Choice(editor, "变量类型").SelectedIndex = 1;
                Check(Input(editor, "可选值").Editor.Text == "本地修改", "Returning to local mode restores its own draft");
                Choice(editor, "变量类型").SelectedIndex = 2;
                Check(Input(editor, "可选值").Editor.Text == "共享草稿", "Returning to shared mode restores its separate draft");
                editor.Close();
            }
            Check(shared["阶段"].options.SequenceEqual(new[] { "准备", "复核" }) && local.variables["阶段"].options.Single() == "本地", "Canceling variable editor never commits scope drafts");
            using (var form = new PromptComposer("EXAMPLE", new List<PromptTemplate> { new PromptTemplate { Name = "长输入", Content = "说明：{{任务描述}}" } }, ".", new FillingPresetStore(Path.Combine(root, "presets.json"))))
            {
                form.Show(); Application.DoEvents();
                var frame = Descendants(form).OfType<FlowInput>().Single(item => item.Editor.AccessibleName == "任务描述");
                Check(frame.Editor.Focused, "Opening a template focuses the variable text rather than its expansion button");
                ExpandedInput(frame, true, "第一段\r\n第二段 {{保留字面}}");
                var preview = Descendants(form).OfType<TextBox>().Single(item => item.AccessibleName == "完整提示词预览，点击展开编辑");
                Check(preview.Text.Contains("第二段 {{保留字面}}"), "Expanded task input feeds back into generated preview without expanding literal braces");
            }
        }
        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls) { yield return child; foreach (Control next in Descendants(child)) yield return next; }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "variable-editor-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                if (args.Length > 1 && args[1] == "--probe") { Probe(root); return 0; }
                Run(root); Console.WriteLine("PASS: " + checks + " variable-editor checks; isolated drafts and fixtures; no config writes or Agent delivery."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
