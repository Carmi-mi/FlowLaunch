using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal sealed class VariableDefinition
    {
        public string type { get; set; }
        public string[] options { get; set; }
        public string @default { get; set; }
        public bool optional { get; set; }
        public string depends_on { get; set; }
        public Dictionary<string, string[]> options_by_value { get; set; }
        internal bool IsSelect { get { return type == "select" || (string.IsNullOrEmpty(type) && options != null); } }
        internal VariableDefinition Clone()
        {
            return new VariableDefinition { type = type, options = options == null ? null : options.ToArray(), @default = @default, optional = optional, depends_on = depends_on,
                options_by_value = options_by_value == null ? null : options_by_value.ToDictionary(p => p.Key, p => p.Value == null ? null : p.Value.ToArray()) };
        }
        internal string[] AllowedOptions(IDictionary<string, string> values)
        {
            if (depends_on == null) return options ?? new string[0];
            string parent; string[] choices;
            return values.TryGetValue(depends_on, out parent) && options_by_value != null && options_by_value.TryGetValue(parent, out choices) ? choices : new string[0];
        }
        private static void ValidateOptions(string[] choices, string name)
        {
            if (choices == null || choices.Length == 0 || choices.Length > 200 || choices.Any(string.IsNullOrWhiteSpace) || choices.Distinct().Count() != choices.Length)
                throw new ArgumentException("下拉变量需要 1–200 个不重复的非空选项：" + name);
        }
        internal static string[] Names(string content)
        {
            return PromptComposer.Variables.Matches(content ?? "").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value.Trim()).Where(n => n != "date" && n != "time" && n != "clipboard").Distinct().ToArray();
        }
        internal static void Validate(PromptWorkflows.WorkflowTemplate template)
        {
            var definitions = template.variables ?? new Dictionary<string, VariableDefinition>();
            foreach (var pair in definitions)
            {
                if (!Names(template.content).Contains(pair.Key) || pair.Value == null) throw new ArgumentException("变量定义不在提示词正文中：" + pair.Key);
                var value = pair.Value;
                if (value.type != null && value.type != "text" && value.type != "select") throw new ArgumentException("变量类型无效：" + pair.Key);
                if (value.IsSelect)
                {
                    ValidateOptions(value.options, pair.Key);
                    if (value.@default != null && !value.options.Contains(value.@default)) throw new ArgumentException("默认值必须属于下拉选项：" + pair.Key);
                }
                if (value.depends_on == null && value.options_by_value == null) continue;
                VariableDefinition parent;
                if (!value.IsSelect || string.IsNullOrWhiteSpace(value.depends_on) || value.depends_on == pair.Key || value.options_by_value == null ||
                    !definitions.TryGetValue(value.depends_on, out parent) || parent == null || !parent.IsSelect || parent.depends_on != null)
                    throw new ArgumentException("分组选项必须引用一个独立下拉变量：" + pair.Key);
                ValidateOptions(parent.options, value.depends_on);
                if (!new HashSet<string>(parent.options).SetEquals(value.options_by_value.Keys)) throw new ArgumentException("分组选项必须覆盖上级变量的全部选项：" + pair.Key);
                foreach (var branch in value.options_by_value) ValidateOptions(branch.Value, pair.Key + " / " + branch.Key);
                if (!new HashSet<string>(value.options).SetEquals(value.options_by_value.Values.SelectMany(items => items))) throw new ArgumentException("下拉选项必须等于各组选项的合集：" + pair.Key);
            }
        }
    }

    internal sealed class VariableEditor : Form
    {
        internal VariableEditor(PromptWorkflows.WorkflowTemplate template)
            : this(template, null) { }
        internal VariableEditor(PromptWorkflows.WorkflowTemplate template, Dictionary<string, VariableDefinition> sharedVariables)
        {
            Text = "变量设置 · " + template.name; BackColor = FlowTheme.Background; ForeColor = FlowTheme.Ink; Font = FlowTheme.Font(10);
            AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(FlowTheme.P(760), FlowTheme.P(780)); MinimumSize = new Size(FlowTheme.P(680), FlowTheme.P(720)); TopMost = false; KeyPreview = true;
            var defs = (template.variables ?? new Dictionary<string, VariableDefinition>()).ToDictionary(p => p.Key, p => p.Value.Clone());
            var names = VariableDefinition.Names(template.content); defs = defs.Where(p => names.Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
            var shared = (sharedVariables ?? new Dictionary<string, VariableDefinition>()).ToDictionary(p => p.Key, p => p.Value.Clone());
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(FlowTheme.P(24)), ColumnCount = 1, RowCount = 12 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            FlowSelect variable = new FlowSelect { Dock = DockStyle.Fill, AccessibleName = "变量" };
            FlowSelect kind = new FlowSelect { Dock = DockStyle.Fill, AccessibleName = "变量类型" }; kind.Items.AddRange(new object[] { "自由填写", "下拉选择（仅本模板）" });
            if (sharedVariables != null) kind.Items.Add("共享下拉（同名通用）");
            Label groupLabel = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            FlowSelect group = new FlowSelect { Dock = DockStyle.Fill, AccessibleName = "选项分组" };
            TextBox options = new TextBox { Multiline = true, AcceptsReturn = true, WordWrap = false, ScrollBars = ScrollBars.Both, AccessibleName = "可选值" };
            TextBox initial = new TextBox { AcceptsReturn = true, AccessibleName = "默认值" };
            var optionsFrame = new FlowInput(options) { Dock = DockStyle.Fill };
            var initialFrame = new FlowInput(initial) { Dock = DockStyle.Fill };
            CheckBox optional = new FlowCheckBox { Text = "允许留空（留空时隐藏对应预览字段）", AutoSize = true, Dock = DockStyle.Fill, AccessibleName = "允许留空" };
            Label error = new Label { Dock = DockStyle.Fill, ForeColor = FlowTheme.Danger, AutoEllipsis = true };
            layout.Controls.Add(new Label { Text = "变量", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 0); layout.Controls.Add(variable, 0, 1);
            layout.Controls.Add(kind, 0, 2); layout.Controls.Add(groupLabel, 0, 3); layout.Controls.Add(group, 0, 4);
            var optionsLabel = new Label { Text = "可选值（每行一个）", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            var defaultLabel = new Label { Text = "默认值（可留空）", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            layout.Controls.Add(optionsLabel, 0, 5); layout.Controls.Add(optionsFrame, 0, 6);
            layout.Controls.Add(defaultLabel, 0, 7); layout.Controls.Add(initialFrame, 0, 8); layout.Controls.Add(optional, 0, 9); layout.Controls.Add(error, 0, 10);
            foreach (int height in new[] { 26, 42, 42, 0, 0, 30 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(height)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (int height in new[] { 26, 44, 34, 42, 60 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(height)));
            string selected = null, selectedGroup = null; bool filling = false; int previousKind = 0;
            var modeDrafts = new Dictionary<string, Dictionary<int, VariableDefinition>>();
            VariableDefinition editing = new VariableDefinition();
            Action flushGroup = () =>
            {
                if (selected != null && selectedGroup != null && editing.options_by_value != null)
                    editing.options_by_value[selectedGroup] = options.Lines.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
            };
            Func<int, VariableDefinition> capture = mode =>
            {
                flushGroup();
                var result = editing.Clone(); result.type = mode > 0 ? "select" : "text";
                result.@default = initial.Text.Length == 0 ? null : initial.Text; result.optional = optional.Checked;
                if (result.IsSelect) result.options = result.options_by_value == null ? options.Lines.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray() : result.options_by_value.Values.SelectMany(items => items).Distinct().ToArray();
                else { result.options = null; result.depends_on = null; result.options_by_value = null; }
                return result;
            };
            Action flush = () =>
            {
                if (selected == null) return;
                editing = capture(kind.SelectedIndex);
                if (kind.SelectedIndex == 2) { shared[selected] = editing.Clone(); defs.Remove(selected); }
                else defs[selected] = editing.Clone();
            };
            Action fillDefinition = () =>
            {
                layout.SuspendLayout();
                selectedGroup = null; initial.Text = editing.@default ?? ""; optional.Checked = editing.optional;
                group.SelectedIndex = -1; group.Items.Clear();
                bool isSelect = kind.SelectedIndex > 0, grouped = isSelect && editing.options_by_value != null;
                groupLabel.Text = grouped ? "选项分组 · " + editing.depends_on : "";
                groupLabel.Visible = group.Visible = grouped;
                layout.RowStyles[3].Height = grouped ? FlowTheme.P(26) : 0; layout.RowStyles[4].Height = grouped ? FlowTheme.P(42) : 0;
                optionsLabel.Visible = optionsFrame.Visible = isSelect;
                layout.RowStyles[5].Height = isSelect ? FlowTheme.P(30) : 0;
                layout.RowStyles[6].SizeType = isSelect ? SizeType.Percent : SizeType.Absolute; layout.RowStyles[6].Height = isSelect ? 100 : 0;
                layout.RowStyles[8].SizeType = isSelect ? SizeType.Absolute : SizeType.Percent; layout.RowStyles[8].Height = isSelect ? FlowTheme.P(44) : 100;
                initial.Multiline = !isSelect; initial.ScrollBars = isSelect ? ScrollBars.None : ScrollBars.Vertical;
                defaultLabel.Text = isSelect ? "默认值（可留空）" : "默认内容（可留空；右上角 ↗ 展开编辑）";
                if (grouped)
                {
                    group.Items.AddRange(editing.options_by_value.Keys.Cast<object>().ToArray());
                    group.SelectedIndex = group.Items.Count > 0 ? 0 : -1; selectedGroup = group.SelectedItem as string;
                    options.Lines = selectedGroup == null ? new string[0] : editing.options_by_value[selectedGroup];
                }
                else options.Lines = editing.options ?? new string[0];
                options.Enabled = group.Enabled = kind.SelectedIndex > 0;
                optionsLabel.Text = kind.SelectedIndex == 2 ? "共享选项（每行一个；保存后应用到所有同名变量）" : "可选值（每行一个；仅当前模板）";
                layout.ResumeLayout(true);
            };
            variable.SelectedIndexChanged += delegate
            {
                flush(); selected = variable.Text; filling = true; VariableDefinition definition;
                bool local = defs.TryGetValue(selected, out definition);
                bool inherited = !local && shared.TryGetValue(selected, out definition);
                editing = definition == null ? new VariableDefinition() : definition.Clone();
                kind.SelectedIndex = inherited ? 2 : editing.IsSelect ? 1 : 0;
                previousKind = kind.SelectedIndex;
                fillDefinition(); filling = false;
            };
            group.SelectedIndexChanged += delegate
            {
                if (filling) return;
                flushGroup(); selectedGroup = group.SelectedItem as string;
                if (selectedGroup != null) options.Lines = editing.options_by_value[selectedGroup];
            };
            kind.SelectedIndexChanged += delegate
            {
                if (filling) return;
                var prior = capture(previousKind);
                Dictionary<int, VariableDefinition> drafts;
                if (!modeDrafts.TryGetValue(selected, out drafts)) modeDrafts[selected] = drafts = new Dictionary<int, VariableDefinition>();
                drafts[previousKind] = prior;
                VariableDefinition definition;
                if (drafts.TryGetValue(kind.SelectedIndex, out definition)) editing = definition.Clone();
                else if (kind.SelectedIndex == 2 && shared.TryGetValue(selected, out definition)) editing = definition.Clone();
                else editing = prior.Clone();
                previousKind = kind.SelectedIndex;
                filling = true; fillDefinition(); filling = false; error.Text = "";
            };
            var footer=new FlowLayoutPanel {Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,4,0,0)};
            var save=new FlowButton("保存变量设置") {Primary=true,Size=new Size(FlowTheme.P(160),FlowTheme.P(38))};
            var cancel=new FlowButton("取消") {DialogResult=DialogResult.Cancel,Size=new Size(FlowTheme.P(100),FlowTheme.P(38))};
            footer.Controls.Add(save);footer.Controls.Add(cancel);layout.Controls.Add(footer,0,11);CancelButton=cancel;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); } };
            save.Click += delegate
            {
                try
                {
                    flush(); SharedVariables.Validate(shared);
                    VariableDefinition.Validate(new PromptWorkflows.WorkflowTemplate { content = template.content, variables = SharedVariables.Resolve(template.content, defs, shared) });
                    template.variables = defs;
                    if (sharedVariables != null) { sharedVariables.Clear(); foreach (var pair in shared) sharedVariables.Add(pair.Key, pair.Value.Clone()); }
                    DialogResult = DialogResult.OK; Close();
                }
                catch (Exception e) { error.Text = e.Message; }
            };
            variable.Items.AddRange(names.Cast<object>().ToArray()); if (names.Length > 0) variable.SelectedIndex = 0; else { save.Enabled = false; error.Text = "请先在正文中添加 {{变量名}}。"; }
        }
    }
}
