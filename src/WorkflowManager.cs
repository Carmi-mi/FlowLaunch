using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal sealed class WorkflowManager : Form
    {
        private bool disposingManager;
        private readonly WorkflowStore store;
        internal readonly WorkflowDocument Document;
        internal bool HasSaved { get; private set; }
        internal bool Embedded { get; private set; }
        internal bool HasUnsavedChanges { get { return dirty; } }
        internal event EventHandler ReturnRequested;
        private readonly ListBox workflows = new FlowTemplateList { Workflows = true }, templates = new FlowTemplateList();
        private readonly TextBox workflowSearch = new TextBox();
        private readonly FlowInput workflowSearchFrame;
        private readonly TextBox workflowName = new TextBox(), directory = new TextBox(), templateName = new TextBox(), content = new TextBox();
        private readonly FlowInput nameFrame, directoryFrame, templateFrame, contentFrame;
        private readonly FlowCard workflowCard = new FlowCard { Title = "我的工作流", HeaderDivider = false, Sidebar = true }, templateCard = new FlowCard { Title = "提示词模板", HeaderDivider = true, FooterTools = true }, editorCard = new FlowCard { Title = "编辑选中项", HeaderDivider=true };
        private readonly FlowButton addWorkflow, deleteWorkflow, addTemplate, deleteTemplate, browse, save, close, variableSettings;
        private readonly Label nameLabel, directoryLabel, templateLabel, contentLabel, variableHint, status;
        private readonly Image crest;
        private PromptWorkflows.WorkflowDefinition selectedWorkflow;
        private PromptWorkflows.WorkflowTemplate selectedTemplate;
        private bool loading, dirty, built;
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        internal WorkflowManager(WorkflowStore store, string group, string templateId)
        {
            this.store = store; Document = store.Edit(); crest = FlowTheme.LoadCrest();
            Text = "FlowLaunch · 启流 · 工作流与提示词管理";
            AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(P(1220), P(790)); MinimumSize = new Size(P(1060), P(720));
            BackColor = FlowTheme.Background; ForeColor = FlowTheme.Ink; Font = FlowTheme.Font(10); TopMost = false; KeyPreview = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            HandleCreated += delegate { int dark = 0; DwmSetWindowAttribute(Handle, 20, ref dark, 4); };
            Controls.Add(workflowCard); Controls.Add(templateCard); Controls.Add(editorCard);
            workflows.ItemHeight = P(40);
            workflows.AccessibleName = "工作流列表"; templates.AccessibleName = "提示词列表";
            workflows.SelectedIndexChanged += delegate { PickWorkflow(); };
            templates.SelectedIndexChanged += delegate { PickTemplate(); };
            workflowCard.BackColor = workflows.BackColor = FlowTheme.Sidebar;
            workflowSearch.AccessibleName = "搜索管理工作流"; FlowTheme.Cue(workflowSearch, "搜索工作流...");
            workflowSearchFrame = new FlowInput(workflowSearch) { Search = true };
            workflowSearch.TextChanged += delegate { FilterWorkflows(); };
            workflowCard.Controls.Add(workflowSearchFrame);
            workflowCard.Controls.Add(workflows); templateCard.Controls.Add(templates);
            addWorkflow = Button("新增工作流", delegate { AddWorkflow(); }, workflowCard);
            deleteWorkflow = Button("删除工作流", delegate { DeleteWorkflow(); }, workflowCard);
            addTemplate = Button("新增提示词", delegate { AddTemplate(); }, templateCard);
            deleteTemplate = Button("删除提示词", delegate { DeleteTemplate(); }, templateCard);
            addWorkflow.AccessibleName = "新增工作流"; deleteWorkflow.AccessibleName = "删除工作流";
            addTemplate.AccessibleName = "新增提示词"; deleteTemplate.AccessibleName = "删除提示词";
            addWorkflow.Text = addTemplate.Text = "新增"; deleteWorkflow.Text = deleteTemplate.Text = "删除";
            deleteWorkflow.Danger = deleteTemplate.Danger = true;
            addWorkflow.Quiet = deleteWorkflow.Quiet = addTemplate.Quiet = deleteTemplate.Quiet = true;
            addWorkflow.Outline = deleteWorkflow.Outline = addTemplate.Outline = deleteTemplate.Outline = true;
            workflowName.AccessibleName = "工作流名称"; directory.AccessibleName = "工作目录";
            templateName.AccessibleName = "提示词名称"; content.AccessibleName = "提示词正文";
            workflowName.MaxLength = 40; templateName.MaxLength = 100;
            content.Multiline = true; content.AcceptsReturn = true; content.AcceptsTab = true; content.ScrollBars = ScrollBars.Vertical; content.MaxLength = 1000000;
            nameFrame = new FlowInput(workflowName); directoryFrame = new FlowInput(directory);
            templateFrame = new FlowInput(templateName); contentFrame = new FlowInput(content);
            directory.Font = FlowTheme.Mono(9.5f);
            contentFrame.EditorPadding = new Padding(P(16), P(14), P(16), P(14));
            content.Font = FlowTheme.Font(10.5f);
            foreach (Control control in new Control[] { nameFrame, directoryFrame, templateFrame, contentFrame }) editorCard.Controls.Add(control);
            foreach (TextBox box in new[] { workflowName, directory, templateName, content }) box.TextChanged += delegate { Edited(box); };
            nameLabel = Label("工作流名称", editorCard); directoryLabel = Label("工作目录（选填）", editorCard);
            FlowTheme.Cue(directory, "可留空，不影响模板使用");
            templateLabel = Label("提示词名称", editorCard); contentLabel = Label("提示词正文", editorCard);
            variableHint = Label("支持 {{变量名}}，使用时自动生成填写项", editorCard); variableHint.Font = FlowTheme.Font(8.5f); variableHint.ForeColor = FlowTheme.Muted; variableHint.TextAlign = ContentAlignment.MiddleRight;
            browse = Button("选择目录", delegate
            {
                var picker=new InlineDirectoryPicker(directory.Text,store.Root);
                InlinePages.Show(this,picker,result=>{if(result==DialogResult.OK)directory.Text=picker.SelectedPath;});
            }, editorCard);
            variableSettings = Button("变量设置（下拉 / 默认值）", delegate
            {
                if (selectedTemplate == null) return;
                InlinePages.Show(this,new VariableEditor(selectedTemplate,Document.SharedVariables),result=>{if(result==DialogResult.OK)MarkDirty(Embedded ? "变量设置已更新，请保存并返回。" : "变量设置已更新，请保存全部。");});
            }, editorCard);
            variableSettings.Quiet = true;
            variableSettings.AccentOutline = true; browse.Outline = true;
            variableHint.Visible = false;
            save = Button("保存全部", delegate { if (SaveAll() && Embedded && ReturnRequested != null) ReturnRequested(this, EventArgs.Empty); }, this); save.Primary = true;
            close = Button("返回", delegate { if (Embedded) { if (ReturnRequested != null) ReturnRequested(this, EventArgs.Empty); } else Close(); }, this);
            close.Quiet = true; close.Outline = true;
            status = Label("", this); status.Font = FlowTheme.Font(9); status.ForeColor = FlowTheme.Muted;
            built = true;
            loading = true; foreach (var workflow in Document.Workflows) workflows.Items.Add(workflow); loading = false;
            var selected = Document.Workflows.FirstOrDefault(w => string.Equals(w.name, group, StringComparison.OrdinalIgnoreCase)) ?? Document.Workflows.FirstOrDefault();
            workflows.SelectedItem = selected;
            if (selected == null) PickWorkflow();
            if (templateId != null && selected != null)
                templates.SelectedItem = selected.templates.FirstOrDefault(t => t.id == templateId) ?? templates.SelectedItem;
            PerformLayout();
        }
        private static int P(int n) { return FlowTheme.P(n); }
        internal void Embed(Control parent)
        {
            Embedded = true; MinimumSize = Size.Empty; TopLevel = false; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
            close.Text = "返回"; close.Visible = true; save.Text = "保存并返回";
            parent.Controls.Add(this); Dock = DockStyle.Fill; Show(); PerformLayout();
        }
        private static FlowButton Button(string text, EventHandler action, Control parent)
        {
            FlowButton button = new FlowButton(text); button.Click += action; parent.Controls.Add(button); return button;
        }
        private static Label Label(string text, Control parent)
        {
            Label label = new Label { Text = text, Font = FlowTheme.Font(9.5f), ForeColor = FlowTheme.Secondary, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.Transparent };
            parent.Controls.Add(label); return label;
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e); if (!built || disposingManager || Disposing || IsDisposed) return;
            int width = ClientSize.Width, height = ClientSize.Height, y = P(Embedded ? 60 : 176);
            bool narrow = width + (Embedded ? P(2) : 0) < P(1160);
            int footerTop = height - P(narrow ? 136 : 102) + (Embedded ? P(1) : 0), footerY = footerTop + P(narrow ? 74 : 32);
            int bodyHeight = footerTop - P(14) - y;
            int sidebarTop = Embedded ? 0 : P(116);
            int templateWidth = Math.Min(P(220), (width - P(278)) / 3);
            workflowCard.Bounds = new Rectangle(0, sidebarTop, P(223), Math.Max(0, footerTop - sidebarTop));
            workflowSearchFrame.Bounds = new Rectangle(P(15), P(8), P(192), P(34));
            workflows.Bounds = new Rectangle(P(11), P(82), P(204), Math.Max(P(40), workflowCard.Height - P(154)));
            int workflowActionWidth = P(90);
            addWorkflow.Bounds = new Rectangle(P(15), workflowCard.Height - P(56), workflowActionWidth, P(36));
            deleteWorkflow.Bounds = new Rectangle(P(117), workflowCard.Height - P(56), workflowActionWidth, P(36));
            templateCard.Bounds = new Rectangle(P(243), y, templateWidth, bodyHeight);
            int editorX = templateCard.Right + P(12);
            editorCard.Bounds = new Rectangle(editorX, y, width - editorX - P(21), bodyHeight);
            templates.Bounds = new Rectangle(P(12), P(71), templateCard.Width - P(24), templateCard.Height - P(143));
            int templateActionWidth = (templateCard.Width - P(32)) / 2;
            addTemplate.Bounds = new Rectangle(P(12), templateCard.Height - P(56), templateActionWidth, P(38));
            deleteTemplate.Bounds = new Rectangle(P(20) + templateActionWidth, templateCard.Height - P(56), templateActionWidth, P(38));
            int inner = editorCard.Width - P(44), nameWidth = Math.Min(P(174), inner / 3);
            nameLabel.Bounds = new Rectangle(P(22), P(63), nameWidth, P(24));
            templateLabel.Bounds = new Rectangle(P(36) + nameWidth, P(63), inner - nameWidth - P(14), P(24));
            nameFrame.Bounds = new Rectangle(P(22), P(92), nameWidth, P(38));
            templateFrame.Bounds = new Rectangle(P(36) + nameWidth, P(92), inner - nameWidth - P(14), P(38));
            directoryLabel.Bounds = new Rectangle(P(22), P(141), inner, P(24));
            directoryFrame.Bounds = new Rectangle(P(22), P(170), inner - P(100), P(38));
            browse.Bounds = new Rectangle(editorCard.Width - P(108), P(170), P(86), P(38));
            contentLabel.Text = "正文 · {{变量名}}";
            contentLabel.Bounds = new Rectangle(P(22), P(225), inner - P(140), P(24));
            variableSettings.Text = "变量设置";
            variableSettings.Bounds = new Rectangle(editorCard.Width - P(142), P(218), P(120), P(38));
            variableHint.TextAlign = ContentAlignment.MiddleLeft;
            variableHint.Bounds = new Rectangle(P(22), P(260), inner, P(22));
            contentFrame.Bounds = new Rectangle(P(22), P(266), inner, Math.Max(P(70), editorCard.Height - P(288)));
            status.TextAlign = ContentAlignment.MiddleRight;
            status.Bounds = new Rectangle(P(23), height - P(28), width - P(46), P(18));
            close.Bounds = new Rectangle(P(15), footerY, P(192), P(36));
            save.Bounds = new Rectangle(width - P(167), footerY, P(144), P(36));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(disposingManager || Disposing || IsDisposed)return;
            base.OnPaint(e);
            bool narrow = ClientSize.Width + (Embedded ? P(2) : 0) < P(1160);
            int footerTop = ClientSize.Height - P(narrow ? 136 : 102) + (Embedded ? P(1) : 0);
            using (var sidebar = new SolidBrush(FlowTheme.Sidebar)) e.Graphics.FillRectangle(sidebar, 0, 0, P(223), ClientSize.Height);
            using (var white = new SolidBrush(FlowTheme.Panel)) e.Graphics.FillRectangle(white, P(224), footerTop, ClientSize.Width - P(224), ClientSize.Height - footerTop);
            using (var line = new Pen(FlowTheme.Divider))
            {
                e.Graphics.DrawLine(line, P(223), 0, P(223), ClientSize.Height);
                e.Graphics.DrawLine(line, P(15), footerTop, P(207), footerTop);
                e.Graphics.DrawLine(line, P(224), footerTop, ClientSize.Width, footerTop);
                e.Graphics.DrawLine(line, P(243), P(Embedded ? 44 : 160), ClientSize.Width - P(21), P(Embedded ? 44 : 160));
            }
            if (Embedded)
            {
                return;
            }
            FlowTheme.Crest(e.Graphics, crest, new RectangleF(P(23), P(19), P(56), P(56)));
            using (Font title = FlowTheme.Font(19, FontStyle.Bold)) FlowTheme.Text(e.Graphics, "工作流与提示词", title, FlowTheme.GoldLight, new Rectangle(P(96), P(15), Width - P(390), P(39)), ContentAlignment.MiddleLeft);
            using (Font subtitle = FlowTheme.Font(9)) FlowTheme.Text(e.Graphics, "选择工作流 → 编辑提示词 → 保存全部", subtitle, FlowTheme.Muted, new Rectangle(P(98), P(56), Width - P(390), P(24)), ContentAlignment.MiddleLeft);
        }
        private void FilterWorkflows()
        {
            if (!built || loading) return;
            loading = true; workflows.BeginUpdate();
            try
            {
                workflows.Items.Clear();
                foreach (var workflow in Document.Workflows.Where(w => (w.name ?? "").IndexOf(workflowSearch.Text, StringComparison.CurrentCultureIgnoreCase) >= 0)) workflows.Items.Add(workflow);
                if (selectedWorkflow != null && workflows.Items.Contains(selectedWorkflow)) workflows.SelectedItem = selectedWorkflow;
            }
            finally { workflows.EndUpdate(); loading = false; }
        }
        private void PickWorkflow()
        {
            if (loading) return;
            loading = true;
            selectedWorkflow = workflows.SelectedItem as PromptWorkflows.WorkflowDefinition;
            workflowName.Text = selectedWorkflow == null ? "" : selectedWorkflow.name;
            if (selectedWorkflow == null) directory.Text = "";
            else
            {
                try { directory.Text = string.IsNullOrWhiteSpace(selectedWorkflow.directory) ? "" : store.DirectoryFor(selectedWorkflow); }
                catch (ArgumentException) { directory.Text = selectedWorkflow.directory; }
            }
            templates.Items.Clear();
            if (selectedWorkflow != null) foreach (var template in selectedWorkflow.templates) templates.Items.Add(template);
            templates.SelectedIndex = templates.Items.Count > 0 ? 0 : -1;
            selectedTemplate = templates.SelectedItem as PromptWorkflows.WorkflowTemplate;
            FillTemplate(); loading = false; Counts();
        }
        private void PickTemplate()
        {
            if (loading) return;
            loading = true; selectedTemplate = templates.SelectedItem as PromptWorkflows.WorkflowTemplate; FillTemplate(); loading = false; Counts();
        }
        private void FillTemplate()
        {
            templateName.Text = selectedTemplate == null ? "" : selectedTemplate.name;
            content.Text = selectedTemplate == null ? "" : (selectedTemplate.content ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            nameFrame.Enabled = directoryFrame.Enabled = browse.Enabled = selectedWorkflow != null;
            templateFrame.Enabled = contentFrame.Enabled = selectedTemplate != null;
        }
        private void Edited(TextBox changed)
        {
            if (loading) return;
            if (selectedWorkflow != null)
            {
                if (changed == workflowName) selectedWorkflow.name = workflowName.Text;
                else if (changed == directory) selectedWorkflow.directory = directory.Text;
            }
            if (selectedTemplate != null)
            {
                if (changed == templateName) selectedTemplate.name = templateName.Text;
                else if (changed == content) selectedTemplate.content = content.Text;
            }
            MarkDirty(Embedded ? "有未保存的修改，点击“保存并返回”后生效。" : "有未保存的修改，点击“保存全部”后生效。"); workflows.Invalidate(); templates.Invalidate();
        }
        private void Counts()
        {
            workflowCard.Detail = templateCard.Detail = "";
            deleteWorkflow.Enabled = addTemplate.Enabled = selectedWorkflow != null; deleteTemplate.Enabled = selectedTemplate != null;
            variableSettings.Enabled = selectedTemplate != null;
            workflowCard.Invalidate(); templateCard.Invalidate();
        }
        private void MarkDirty(string message) { dirty = true; close.Text = "返回"; SetStatus(message, false); Counts(); }
        private void SetStatus(string message, bool error) { status.ForeColor = error ? FlowTheme.Danger : FlowTheme.Muted; status.Text = message; }
        internal void AddWorkflow()
        {
            workflowSearch.Text = "";
            int n = 1; string name;
            do { name = "WORKFLOW_" + n++; } while (Document.Workflows.Any(w => string.Equals(w.name, name, StringComparison.OrdinalIgnoreCase)));
            var workflow = new PromptWorkflows.WorkflowDefinition { name = name, directory = "", include_promptdock = false, templates = new PromptWorkflows.WorkflowTemplate[0], SharedDefinitions = Document.SharedVariables };
            Document.Workflows.Add(workflow); workflows.Items.Add(workflow); workflows.SelectedItem = workflow;
            MarkDirty("已新增工作流。填写名称后即可添加提示词，目录可留空。"); workflowName.Focus(); workflowName.SelectAll();
        }
        internal void DeleteWorkflow()
        {
            if (selectedWorkflow == null) return;
            int index = workflows.SelectedIndex;
            Document.Workflows.Remove(selectedWorkflow); workflows.Items.Remove(selectedWorkflow);
            if (workflows.Items.Count > 0) workflows.SelectedIndex = Math.Min(index, workflows.Items.Count - 1); else PickWorkflow();
            MarkDirty("已从轮盘移除工作流；尚未保存，磁盘中的项目文件保持原样。");
        }
        internal void AddTemplate()
        {
            if (selectedWorkflow == null) return;
            int n = 1; string name;
            do { name = "新提示词 " + n++; } while (selectedWorkflow.templates.Any(t => t.name == name));
            var template = new PromptWorkflows.WorkflowTemplate { id = Guid.NewGuid().ToString("N"), name = name, content = "请完成以下任务：\r\n{{任务描述}}" };
            selectedWorkflow.templates = selectedWorkflow.templates.Concat(new[] { template }).ToArray();
            templates.Items.Add(template); templates.SelectedItem = template;
            MarkDirty("已新增提示词，可用 {{变量名}} 定义填写项。"); templateName.Focus(); templateName.SelectAll();
        }
        internal void DeleteTemplate()
        {
            if (selectedTemplate == null) return;
            int index = templates.SelectedIndex;
            selectedWorkflow.templates = selectedWorkflow.templates.Where(t => t != selectedTemplate).ToArray();
            templates.Items.Remove(selectedTemplate);
            if (templates.Items.Count > 0) templates.SelectedIndex = Math.Min(index, templates.Items.Count - 1); else PickTemplate();
            MarkDirty(Embedded ? "已移除选中的提示词；保存并返回后生效。" : "已移除选中的提示词；保存全部后生效。");
        }
        internal bool SaveAll()
        {
            try
            {
                foreach (var workflow in Document.Workflows)
                    foreach (var template in workflow.templates)
                        if (template.variables != null) template.variables = template.variables.Where(p => VariableDefinition.Names(template.content).Contains(p.Key)).ToDictionary(p => p.Key, p => p.Value);
                store.Save(Document); HasSaved = true; dirty = false; close.Text = "返回";
                SetStatus(Embedded ? "已保存，正在返回填写页。" : "已保存。关闭管理页后，轮盘与模板页会更新。", false); workflows.Invalidate(); templates.Invalidate(); return true;
            }
            catch (Exception e) { SetStatus(e.Message, true); return false; }
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!Embedded && !CanLeave()) e.Cancel = true;
            base.OnFormClosing(e);
        }
        internal bool CanLeave(DialogResult? decision = null)
        {
            if (!dirty) return true;
            var answer = decision ?? MessageBox.Show(TopLevelControl ?? this, "有未保存的修改。是否保存后返回？", "工作流与提示词", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return answer == DialogResult.No || (answer == DialogResult.Yes && SaveAll());
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.S) { save.PerformClick(); e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { if (Embedded) { if (ReturnRequested != null) ReturnRequested(this, EventArgs.Empty); } else Close(); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !disposingManager) {
                disposingManager=true;
                try{base.Dispose(true);}finally{crest.Dispose();}
            }else base.Dispose(disposing);
        }
    }
}
