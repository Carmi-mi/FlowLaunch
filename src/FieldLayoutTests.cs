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
    internal static class FieldLayoutTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target); }
        private static VariableDefinition Choice(bool optional = false) { return new VariableDefinition { type = "select", options = new[] { "选项甲", "选项乙" }, @default = optional ? null : "选项甲", optional = optional }; }
        private static void Capture(Form form, string path)
        { using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(path); } }
        private static void Fit(PromptComposer form)
        {
            var frames = Field<List<FlowInput>>(form, "fieldFrames"); var labels = Field<List<Label>>(form, "fieldLabels");
            var body = Field<Panel>(form, "fieldBody"); var panel = Field<Panel>(form, "fields");
            Check(!panel.HorizontalScroll.Visible, "Variable area never needs a horizontal scrollbar");
            for (int i = 0; i < frames.Count; i++)
            {
                Check(body.ClientRectangle.Contains(frames[i].Bounds) && body.ClientRectangle.Contains(labels[i].Bounds), "Label and input stay inside the field grid");
                Check(!labels[i].Bounds.IntersectsWith(frames[i].Bounds) && frames[i].Width >= FlowTheme.P(168), "Label does not overlap a readable input");
                if (labels[i].Bottom <= frames[i].Top)
                {
                    using (var graphics = labels[i].CreateGraphics())
                    using (var format = new StringFormat())
                    {
                        int characters, lines;
                        graphics.MeasureString(labels[i].Text, labels[i].Font, new SizeF(labels[i].Width, labels[i].Height), format, out characters, out lines);
                        Check(characters >= labels[i].Text.Length && !labels[i].AutoEllipsis, "Complete long variable name fits its wrapping label");
                    }
                    Check(frames[i].Top - labels[i].Bottom == FlowTheme.P(6), "Stacked label has a compact gap above its input");
                }
                else Check(frames[i].Left - labels[i].Right == FlowTheme.P(12) && labels[i].Top == frames[i].Top && labels[i].Height == frames[i].Height, "Inline label and input share their centerline with a compact gap");
                for (int j = i + 1; j < frames.Count; j++) Check(!frames[i].Bounds.IntersectsWith(frames[j].Bounds), "Inputs never overlap");
            }
        }
        private static void Run(string root)
        {
            string chinese = string.Concat(Enumerable.Repeat("需要完整显示并且能够自动换行的长变量名称", 6));
            string english = string.Concat(Enumerable.Repeat("ConfigurationScope_", 12));
            var shortTemplate = new PromptWorkflows.WorkflowTemplate { id = "compact", name = "短变量与下拉组合", content = "{{数据集}} / {{地区}} / {{股票池}} / {{Delay}} / {{研究模式}}\n中性化：{{中性化方式}}", variables = new Dictionary<string, VariableDefinition> {
                { "地区", Choice() }, { "股票池", Choice() }, { "Delay", Choice() }, { "研究模式", Choice() }, { "中性化方式", Choice(true) } } };
            var longTemplate = new PromptWorkflows.WorkflowTemplate { id = "long", name = "长变量与多行输入", content = "{{地区}} / {{股票池}}\n{{" + chinese + "}}\n{{" + english + "}}\n{{输入内容}}", variables = new Dictionary<string, VariableDefinition> {
                { "地区", Choice() }, { "股票池", Choice() }, { chinese, Choice(true) } } };
            string bundled = Path.Combine(root, "defaults.json");
            File.WriteAllText(bundled, new JavaScriptSerializer().Serialize(new[] { new PromptWorkflows.WorkflowDefinition { name = "DEMO", directory = "", templates = new[] { shortTemplate, longTemplate } } }));
            var store = new WorkflowStore(Path.Combine(root, "settings.json"), bundled, root);
            using (var form = new PromptComposer("DEMO", store.Templates(store.Load()), "", new FillingPresetStore(Path.Combine(root, "presets.json")), store))
            {
                form.Opacity = 0; form.Show(); Application.DoEvents();
                var inputs = Field<Dictionary<string, TextBox>>(form, "values"); inputs["数据集"].Text = "example_dataset";
                foreach (var size in new[] { form.Size, form.MinimumSize, new Size(FlowTheme.P(1440), FlowTheme.P(960)) })
                {
                    form.Size = size; Application.DoEvents(); Fit(form);
                    var frames = Field<List<FlowInput>>(form, "fieldFrames");
                    var labels = Field<List<Label>>(form, "fieldLabels");
                    if (Field<Panel>(form, "fieldBody").Width >= FlowTheme.P(700)) Check(frames[0].Top == frames[1].Top && frames[2].Top == frames[3].Top && frames[4].Top == frames[5].Top, "Related short choices occupy balanced pairs when enough width is available");
                    else Check(frames[1].Top < frames[2].Top && frames[3].Top < frames[4].Top, "Narrow windows fall back to readable single-column choices");
                    Check(frames[0].Left==labels[0].Left && frames[0].Width>=FlowTheme.P(168), "Short free-text variables share the same label-above-input layout");
                    Check(labels.All(label=>label.TextAlign==ContentAlignment.TopLeft),"Every variable uses the same label alignment above its input");
                    Check(inputs["数据集"].Text == "example_dataset", "Resizing preserves entered data");
                    if (size.Height >= FlowTheme.P(820)) Check(frames.All(frame => frame.Bottom <= Field<Panel>(form, "fields").ClientSize.Height), "All six compact inputs fit with the unified parameter grid at normal heights");
                    Check(Field<FlowCard>(form, "previewCard").Height >= FlowTheme.P(164), "Compact form still leaves a usable expandable preview");
                    Capture(form, Path.Combine(root, "compact-" + size.Width + ".png"));
                }
                Field<ListBox>(form, "list").SelectedIndex = 1; Application.DoEvents();
                foreach (var size in new[] { form.MinimumSize, new Size(FlowTheme.P(1120), FlowTheme.P(820)), new Size(FlowTheme.P(1440), FlowTheme.P(960)) })
                {
                    form.Size = size; Application.DoEvents(); Fit(form);
                    var frames = Field<List<FlowInput>>(form, "fieldFrames"); var labels = Field<List<Label>>(form, "fieldLabels");
                    Check(labels[2].Height > FlowTheme.P(20) && labels[3].Height > FlowTheme.P(20), "Long Chinese names and unbroken identifiers wrap onto multiple lines");
                    Check(frames[2].Left == 0 && frames[3].Left == 0 && frames[4].Left == 0, "Long labels and multiline text have the full grid width");
                    var panel = Field<Panel>(form, "fields"); panel.AutoScrollPosition = new Point(0, 10000); Application.DoEvents();
                    Check(frames.Last().RectangleToScreen(frames.Last().ClientRectangle).Bottom <= panel.RectangleToScreen(panel.ClientRectangle).Bottom + 1, "Last field remains reachable when long labels require scrolling");
                    panel.AutoScrollPosition = Point.Empty; Capture(form, Path.Combine(root, "long-" + size.Width + ".png"));
                }
                Field<ListBox>(form, "list").SelectedIndex = 0;
                Check(Field<Dictionary<string, TextBox>>(form, "values")["数据集"].Text == "example_dataset", "Template switches retain existing input drafts");
                Check(!File.Exists(store.UserPath), "Layout changes do not write workflow configuration");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "field-layout-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                Run(root); Console.WriteLine("PASS: " + checks + " variable-layout checks; compact pairs, full-width text, long Chinese/English labels, resizing, scrolling and drafts; isolated fixtures only."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
