using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal sealed partial class PromptComposer : Form
    {
        private readonly List<PromptTemplate> templates;
        private readonly ListBox list = new FlowTemplateList { Tabs=true,MultiColumn=true,ColumnWidth=150,HorizontalScrollbar=true };
        private readonly ListBox workflows = new FlowTemplateList { Workflows=true };
        private readonly TextBox templateSearch = new TextBox();
        private readonly FlowInput templateSearchFrame;
        private readonly Dictionary<string,List<PromptTemplate>> workflowTemplates = new Dictionary<string,List<PromptTemplate>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string,string> selectedTemplates = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        private List<PromptWorkflows.WorkflowDefinition> library;
        private bool loadingWorkflows;
        private readonly Panel fields = new Panel { AutoScroll = true, BackColor = FlowTheme.Panel };
        private readonly Panel fieldBody = new Panel { BackColor = FlowTheme.Panel };
        private readonly TextBox preview = new TextBox();
        private readonly Label status = new Label();
        private readonly TextBox search = new TextBox();
        private readonly FlowInput searchFrame;
        private readonly FlowCard taskCard = new FlowCard { Title = "任务参数", HeaderDivider = false, ProgressHeader = true };
        private readonly FlowCard previewCard = new FlowCard { Title = "提示词预览", Parchment = true };
        private readonly FlowButton previewEdit;
        private readonly FlowCard settings = new FlowCard();
        private readonly FillingPresetStore presetStore;
        private readonly FlowSelect presetChoice = new FlowSelect { AccessibleName = "填写预设", Placeholder = "常用配置" };
        private readonly FlowButton presetSave, presetUpdate, presetDelete;
        private List<FillingPreset> visiblePresets = new List<FillingPreset>();
        private bool loadingPresets;
        private readonly FlowSelect pasteKey = new FlowSelect(), sendKey = new FlowSelect();
        private readonly NumericUpDown delay = new NumericUpDown();
        private readonly FlowSelect deliveryClient = new FlowSelect { AccessibleName="投递客户端",Placeholder="选择客户端" };
        private readonly FlowSelect deliveryProject = new FlowSelect { AccessibleName="目标项目",Placeholder="选择项目",WhiteWhenDisabled=true };
        private readonly FlowButton clientSettings = new FlowButton("↗ 客户端设置") { Quiet=true };
        private readonly Label deliveryLabel = new Label { Text="目标 Agent",TextAlign=ContentAlignment.MiddleLeft,ForeColor=FlowTheme.Muted,BackColor=FlowTheme.Panel };
        private List<ClientProfile> clientProfiles;
        private bool hasWorkflowProject, loadingDeliveryTargets;
        private string outputIssue;
        private readonly Dictionary<string, TextBox> values = new Dictionary<string, TextBox>();
        private readonly Dictionary<string, FlowSelect> selectors = new Dictionary<string, FlowSelect>();
        private readonly List<Label> fieldLabels = new List<Label>();
        private readonly List<FlowInput> fieldFrames = new List<FlowInput>();
        private readonly Dictionary<PromptTemplate, Dictionary<string, string>> drafts = new Dictionary<PromptTemplate, Dictionary<string, string>>();
        private readonly Dictionary<PromptTemplate, string> previews = new Dictionary<PromptTemplate, string>();
        private readonly Image crest;
        private readonly Icon windowIcon;
        private string group;
        private readonly string clipboard;
        private readonly WorkflowStore workflowStore;
        private WorkflowManager managementView;
        private Panel managementHost;
        private Dictionary<Control, bool> fillingVisibility;
        private PromptWorkflows.WorkflowDefinition managedWorkflow;
        private string projectPath;
        private readonly DateTime now = DateTime.Now;
        private readonly FlowButton back, minimize, maximize, close, manager, tuning, drag, copy, paste, submit;
        private readonly ToolTip tips = new ToolTip { Active=false };
        private PromptTemplate current;
        private bool delivering, consumed, rendering, built, layingOutFields, updatingChoices, editingPreview;
        private bool disposingComposer;
        internal static readonly Regex Variables = new Regex(@"\{\{\s*([^{}]+?)\s*\}\}", RegexOptions.Compiled);
        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam);

        internal PromptComposer(string group, List<PromptTemplate> templates, string directory = null)
            : this(group, templates, directory, FillingPresetStore.Default) { }
        internal PromptComposer(string group, List<PromptTemplate> templates, string directory, FillingPresetStore presetStore)
            : this(group, templates, directory, presetStore, WorkflowStore.Default) { }
        internal PromptComposer(string group, List<PromptTemplate> templates, string directory, FillingPresetStore presetStore, WorkflowStore workflowStore)
        {
            this.group = group; this.templates = templates;
            this.workflowStore = workflowStore;
            this.presetStore = presetStore;
            projectPath = directory ?? templates.Select(t => t.ProjectPath).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? group;
            crest = FlowTheme.LoadCrest();
            windowIcon = FlowTheme.LoadIcon(); Icon = windowIcon;
            try { clipboard = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch (ExternalException) { clipboard = ""; }
            Text = "FlowLaunch · 启流 · " + group; AccessibleName = Text;
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None;
            Size = new Size(P(1180), P(800)); MinimumSize = new Size(P(1000), P(720));
            StartPosition = FormStartPosition.CenterScreen; Font = FlowTheme.Font(10);
            BackColor = FlowTheme.Background; ForeColor = FlowTheme.Ink; TopMost = false; KeyPreview = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);

            back = Button("返回填写", delegate { if (!delivering && managementView != null) ReturnToFilling(); });
            back.Quiet = true;
            back.Outline = true; back.Visible = false;
            minimize = Button("—", delegate { WindowState = FormWindowState.Minimized; }); minimize.Quiet = true;
            maximize = Button("□", delegate { ToggleMaximize(); }); maximize.Quiet = true;
            close = Button("×", delegate { Close(); }); close.Quiet = true; close.Font = FlowTheme.Font(17);
            close.Danger = true;
            foreach (FlowButton button in new[] { minimize, maximize, close }) {button.Caption=true;button.TabStop=false;}
            minimize.AccessibleName = "最小化"; maximize.AccessibleName = "最大化或还原"; close.AccessibleName = "关闭";
            manager = Button("☷  管理工作流", delegate { ManageLibrary(); }); manager.Quiet = true;
            manager.Font = FlowTheme.Font(9);
            manager.Outline = true;
            manager.Surface = FlowTheme.Panel;
            tuning = Button("⚙  设置", delegate { ToggleSettings(); }); tuning.Quiet = true;
            tuning.Outline = true;
            drag = new FlowButton("↓ 拖入") { Quiet = true };
            drag.Outline = drag.DragHint = true;
            drag.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && HasText()) drag.DoDragDrop(new DataObject(DataFormats.UnicodeText, preview.Text), DragDropEffects.Copy);
            };
            copy = Button("复制", delegate
            {
                if (!HasText()) return;
                try { Clipboard.SetText(preview.Text); status.Text = "已复制完整提示词"; }
                catch (ExternalException) { status.Text = "剪贴板忙，请重试"; }
            });
            copy.Quiet = true;
            copy.Outline = true;
            paste = Button("粘贴到 Agent", async delegate { await Deliver(false); }); paste.Primary = true;
            submit = Button("粘贴并发送", async delegate { await Deliver(true); });
            submit.Strong = submit.Outline = true;
            copy.Enabled = paste.Enabled = submit.Enabled = drag.Enabled = false;
            foreach (Control control in new Control[] { back, minimize, maximize, close, manager, tuning, drag, copy, paste, submit }) Controls.Add(control);
            tips.SetToolTip(drag, "按住此处，将完整提示词以纯文本拖入目标输入框；不会发送。");

            search.AccessibleName = "搜索工作流";
            searchFrame = new FlowInput(search) { Search = true }; Controls.Add(searchFrame);
            FlowTheme.Cue(search, "搜索工作流…");
            search.TextChanged += delegate { FilterWorkflows(search.Text); };
            workflows.AccessibleName="工作流列表";workflows.BackColor=FlowTheme.Sidebar;workflows.ItemHeight=P(40);Controls.Add(workflows);
            workflows.SelectedIndexChanged+=delegate {if(!loadingWorkflows && workflows.SelectedItem is PromptWorkflows.WorkflowDefinition)SwitchWorkflow((PromptWorkflows.WorkflowDefinition)workflows.SelectedItem);};
            templateSearch.AccessibleName="搜索模板";FlowTheme.Cue(templateSearch,"搜索模板…");
            templateSearchFrame=new FlowInput(templateSearch){Search=true};Controls.Add(templateSearchFrame);
            templateSearch.TextChanged+=delegate{Filter(templateSearch.Text);};
            list.AccessibleName = "提示词模板";
            list.SelectedIndexChanged += delegate { SelectTemplate(list.SelectedItem as PromptTemplate); };
            Controls.Add(list);
            fields.AccessibleName = "模板变量"; FlowTheme.Dark(fields);
            fields.SizeChanged += delegate { LayoutFields(); };
            fields.Controls.Add(fieldBody);
            taskCard.Controls.Add(fields); Controls.Add(taskCard);
            presetSave = Button("保存预设", delegate { SavePreset(); });
            presetUpdate = Button("更新预设", delegate { UpdatePreset(); });
            presetDelete = Button("删除", delegate { DeletePreset(); });
            presetDelete.Danger = true;
            presetSave.Quiet = presetUpdate.Quiet = presetDelete.Quiet = true;
            presetSave.AccentOutline = true; presetUpdate.Outline = presetDelete.Outline = true;
            presetChoice.Font = FlowTheme.Font(9); presetSave.Font = presetUpdate.Font = presetDelete.Font = FlowTheme.Font(9);
            taskCard.Controls.Add(presetChoice); taskCard.Controls.Add(presetSave); taskCard.Controls.Add(presetUpdate); taskCard.Controls.Add(presetDelete);
            tips.SetToolTip(presetChoice, "选择预设，快速填写当前提示词");
            tips.SetToolTip(presetSave, "新建预设，以非空填写项按顺序用 / 命名");
            tips.SetToolTip(presetUpdate, "用当前填写项覆盖选中的预设，并按输入重新命名");
            tips.SetToolTip(presetDelete, "删除选中的预设，保留当前填写内容");
            presetChoice.SelectedIndexChanged += delegate
            {
                if (loadingPresets) return;
                presetUpdate.Enabled = presetDelete.Enabled = presetChoice.SelectedIndex >= 0;
                if (presetChoice.SelectedIndex < 0 || presetChoice.SelectedIndex >= visiblePresets.Count) return;
                try { ApplyFillingPreset(visiblePresets[presetChoice.SelectedIndex].id); }
                catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; ReloadPresets(null); status.Text = e.Message; }
            };
            preview.Multiline = true; preview.AcceptsReturn = true; preview.ScrollBars = ScrollBars.Vertical;
            preview.BorderStyle = BorderStyle.None; preview.BackColor = FlowTheme.Preview; preview.ForeColor = FlowTheme.Ink;
            preview.Font = FlowTheme.Font(10.5f); preview.AccessibleName = "完整提示词预览，点击展开编辑";
            FlowScrollbars.Attach(preview);
            preview.ReadOnly = true; preview.Cursor = Cursors.Hand;
            preview.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) EditPreview(); };
            preview.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.F2) { e.SuppressKeyPress = true; EditPreview(); } };
            previewCard.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) EditPreview(); };
            tips.SetToolTip(preview, "点击在当前页面展开编辑；Enter / F2 也可打开");
            preview.TextChanged += delegate
            {
                if (!rendering && current != null) previews[current] = preview.Text;
                if (!rendering) RefreshOutputState();
                previewCard.Detail = ""; previewCard.Invalidate();
            };
            previewCard.Controls.Add(preview); Controls.Add(previewCard);
            previewEdit = new FlowButton("点击展开编辑") { Quiet = true, Outline = true, Font = FlowTheme.Font(9), AccessibleName = "展开完整提示词编辑" };
            previewEdit.Click += delegate { EditPreview(); }; previewCard.Controls.Add(previewEdit);previewCard.Controls.Add(drag);
            status.Font = FlowTheme.Font(9); status.ForeColor = FlowTheme.Muted; status.TextAlign = ContentAlignment.MiddleRight; status.BackColor = Color.Transparent;
            status.Text = "点击粘贴后，再选择目标输入框"; Controls.Add(status);
            foreach(Control control in new Control[]{deliveryLabel,deliveryClient,deliveryProject,clientSettings})Controls.Add(control);
            LoadDeliveryTargets();
            deliveryClient.SelectedIndexChanged+=delegate { if (!loadingDeliveryTargets) UpdateDeliveryTargetState(); };
            clientSettings.Click+=delegate {
                if(delivering)return;
                try { InlinePages.Show(this,new ClientSettingsDialog(ClientProfileStore.Default.Load()),result=>{if(result==DialogResult.OK)LoadDeliveryTargets();}); }
                catch(Exception error){status.Text=error.Message;}
            };
            tips.SetToolTip(deliveryClient,"手动点选保留原有行为；选择客户端后，自动发现、唤起并进入项目选择流程。");
            tips.SetToolTip(deliveryProject,"项目来自 FlowLaunch 工作流目录；不会把目录说明附加到提示词正文。");

            pasteKey.Items.AddRange(new object[] { "Ctrl+V", "Ctrl+Shift+V", "Shift+Insert" }); pasteKey.SelectedIndex = 0;
            sendKey.Items.AddRange(new object[] { "Enter", "Ctrl+Enter", "Shift+Enter", "Alt+Enter" }); sendKey.SelectedIndex = 0;
            delay.Minimum = 100; delay.Maximum = 3000; delay.Increment = 100; delay.Value = 500;
            foreach (Control control in new Control[] { pasteKey, sendKey, delay })
            {
                control.BackColor = FlowTheme.Input; control.ForeColor = FlowTheme.Ink; control.Font = FlowTheme.Font(9.5f);
                FlowTheme.Dark(control); settings.Controls.Add(control);
            }
            foreach (string text in new[] { "粘贴按键", "发送按键", "发送前等待 · ms" })
                settings.Controls.Add(new Label { Text = text, Font = FlowTheme.Font(9), ForeColor = FlowTheme.Muted, AutoSize = false });
            settings.Visible = false; Controls.Add(settings);
            Shown += delegate { Control first = fieldFrames.SelectMany(frame => frame.Controls.Cast<Control>()).FirstOrDefault(control => !(control is FlowButton) && control.Visible && control.CanSelect); if (first != null) first.Focus(); else preview.Focus(); };
            workflowTemplates[group]=new List<PromptTemplate>(templates);ReloadWorkflows();built = true; Filter(""); PerformLayout();
        }
        private static int P(int value) { return FlowTheme.P(value); }
        private void ReloadWorkflows()
        {
            library=workflowStore.Load();
            if(!library.Any(w=>w.name==group))library.Insert(0,new PromptWorkflows.WorkflowDefinition{name=group,directory=projectPath,templates=new PromptWorkflows.WorkflowTemplate[0]});
            FilterWorkflows(search.Text);
        }
        private void FilterWorkflows(string query)
        {
            if(library==null)return;loadingWorkflows=true;
            try {workflows.BeginUpdate();workflows.Items.Clear();foreach(var w in library.Where(w=>w.name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0))workflows.Items.Add(w);
                for(int i=0;i<workflows.Items.Count;i++)if(((PromptWorkflows.WorkflowDefinition)workflows.Items[i]).name==group){workflows.SelectedIndex=i;break;}
            }finally{workflows.EndUpdate();loadingWorkflows=false;}
        }
        private void SwitchWorkflow(PromptWorkflows.WorkflowDefinition workflow)
        {
            using (FlowTheme.BatchLayout(this))
            {
                if(delivering || managementView!=null || workflow.name==group)return;
                if(current!=null)selectedTemplates[group]=current.SourceId;
                SelectTemplate(null);workflowTemplates[group]=new List<PromptTemplate>(templates);
                group=workflow.name;projectPath=workflowStore.DirectoryFor(workflow);
                List<PromptTemplate> next;
                if(!workflowTemplates.TryGetValue(group,out next)) {
                    next=workflowStore.Templates(library).Where(t=>t.Tags.Contains(group)).ToList();
                    foreach(var template in next) {
                        var old=drafts.Keys.FirstOrDefault(t=>t.SourceId==template.SourceId && t.Tags.Intersect(template.Tags).Any() && t.Content==template.Content);
                        if(old!=null){drafts[template]=new Dictionary<string,string>(drafts[old]);if(previews.ContainsKey(old))previews[template]=previews[old];}
                    }
                }
                templates.Clear();templates.AddRange(next);workflowTemplates[group]=new List<PromptTemplate>(next);
                consumed=false;templateSearch.Text="";Filter("");
                string selected;if(selectedTemplates.TryGetValue(group,out selected))for(int i=0;i<list.Items.Count;i++)if(((PromptTemplate)list.Items[i]).SourceId==selected){list.SelectedIndex=i;break;}
                deliveryProject.SelectedIndex=-1;LoadDeliveryTargets();Text="FlowLaunch · 启流 · "+group;AccessibleName=Text;
                PerformLayout();Invalidate();
            }
        }

        private void LoadDeliveryTargets()
        {
            loadingDeliveryTargets = true;
            try
            {
                var definitions = workflowStore.Load();
                var workflow = definitions.FirstOrDefault(w => string.Equals(w.name, group, StringComparison.OrdinalIgnoreCase));
                hasWorkflowProject = workflowStore.ProjectDirectoryFor(workflow) != null;
                string selected = (deliveryClient.SelectedItem as ClientProfile) == null ? null : ((ClientProfile)deliveryClient.SelectedItem).id;
                var previousProject = deliveryProject.SelectedItem as DeliveryProject;
                deliveryClient.SelectedIndex = -1; deliveryClient.Items.Clear(); deliveryClient.Items.Add("手动点选输入框");
                try { clientProfiles = ClientProfileStore.Default.Load(); deliveryClient.Items.AddRange(clientProfiles.Cast<object>().ToArray()); }
                catch (Exception error) { clientProfiles = new List<ClientProfile>(); status.Text = "客户端设置读取失败：" + error.Message; }
                deliveryClient.SelectedIndex = selected == null ? 0 : Math.Max(0, clientProfiles.FindIndex(p => p.id == selected) + 1);
                deliveryProject.SelectedIndex = -1; deliveryProject.Items.Clear();
                foreach (var configured in definitions.Where(w => !string.IsNullOrWhiteSpace(w.directory)))
                    deliveryProject.Items.Add(new DeliveryProject { Name = configured.name, Path = workflowStore.ProjectDirectoryFor(configured) });
                if (hasWorkflowProject)
                {
                    var projects = deliveryProject.Items.Cast<DeliveryProject>().ToList();
                    int index = previousProject == null ? -1 : projects.FindIndex(p => string.Equals(p.Name, previousProject.Name, StringComparison.OrdinalIgnoreCase) && string.Equals(p.Path, previousProject.Path, StringComparison.OrdinalIgnoreCase));
                    if (index < 0) index = projects.FindIndex(p => string.Equals(p.Name, group, StringComparison.OrdinalIgnoreCase));
                    deliveryProject.SelectedIndex = index;
                }
            }
            finally { loadingDeliveryTargets = false; }
            UpdateDeliveryTargetState();
        }
        private void UpdateDeliveryTargetState()
        {
            var profile = deliveryClient.SelectedItem as ClientProfile;
            if (!hasWorkflowProject) deliveryProject.SelectedIndex = -1;
            deliveryProject.Enabled = profile != null && hasWorkflowProject;
            deliveryProject.Placeholder = hasWorkflowProject ? "选择项目" : "普通会话";
            if (profile != null && sendKey.Items.Contains(profile.sendKey)) sendKey.Text = profile.sendKey;
            status.Text = profile == null ? "点击粘贴后，再选择目标输入框" : hasWorkflowProject
                ? "将打开目标项目的新会话；需手动确认项目时仅粘贴"
                : "未设置工作目录，将新建普通会话，需手动确认会话时仅粘贴";
        }
        private DeliveryProject ResolveDeliveryProject()
        {
            var definitions = workflowStore.Load();
            var workflow = definitions.FirstOrDefault(w => string.Equals(w.name, group, StringComparison.OrdinalIgnoreCase));
            if (workflowStore.ProjectDirectoryFor(workflow) == null)
            {
                hasWorkflowProject = false; UpdateDeliveryTargetState(); return null;
            }
            var selected = deliveryProject.SelectedItem as DeliveryProject;
            var configured = selected == null ? null : definitions.FirstOrDefault(w => string.Equals(w.name, selected.Name, StringComparison.OrdinalIgnoreCase));
            string path = workflowStore.ProjectDirectoryFor(configured);
            if (path == null || !string.Equals(path, selected.Path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("目标项目配置已变化，请重新选择工作流和目标项目。");
            ClientDelivery.ValidateProject(path);
            return new DeliveryProject { Name = configured.name, Path = path };
        }
        private static FlowButton Button(string text, EventHandler action)
        {
            FlowButton button = new FlowButton(text); button.Click += action; return button;
        }
        private void ToggleMaximize()
        {
            MaximizedBounds = Screen.FromControl(this).WorkingArea;
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }
        private void EditPreview()
        {
            if (current == null || delivering || editingPreview) return;
            editingPreview = true;
            var editor = new PreviewEditor(preview.Text, preview.SelectionStart);
            try { InlinePages.Show(this,editor,result => {
                editingPreview=false;
                if(result==DialogResult.OK){preview.Text=editor.EditedText;status.Text=outputIssue ?? "完整提示词已更新，可继续复制或粘贴。";}
            }); }
            catch { editingPreview=false;editor.Dispose();throw; }
        }
        internal void ManageLibrary()
        {
            using (FlowTheme.BatchLayout(this))
            {
                if (delivering || ActiveInlinePage!=null) return;
                if (managementView != null) { managementView.Focus(); return; }
                try
                {
                    var view = new WorkflowManager(workflowStore, group, current == null ? null : current.SourceId);
                    managedWorkflow = view.Document.Workflows.FirstOrDefault(w => w.name == group);
                    fillingVisibility = Controls.Cast<Control>().ToDictionary(control => control, control => control.Visible);
                    managementView = view;
                    foreach (Control control in fillingVisibility.Keys)
                        if (control != back && control != minimize && control != maximize && control != close) control.Hide();
                    if (managementHost == null) { managementHost = new FlowPageHost { BackColor = FlowTheme.Background, Visible = false }; Controls.Add(managementHost); }
                    view.ReturnRequested += delegate { ReturnToFilling(); };
                    back.Visible=false; Text = "FlowLaunch · 启流 · 工作流与提示词管理"; AccessibleName = Text;
                    managementHost.Bounds = new Rectangle(P(1), P(116), ClientSize.Width-P(2), ClientSize.Height-P(117));
                    view.Embed(managementHost); managementHost.Show(); managementHost.BringToFront(); Invalidate();
                }
                catch (Exception e) { RestoreFillingView(); status.Text=e.Message; }
            }
        }

        internal bool ReturnToFilling(DialogResult? decision = null)
        {
            if (managementView == null) return true;
            if (decision==null && managementView.HasUnsavedChanges) { AskBeforeLeaving(answer=>ReturnToFilling(answer));return false; }
            if (!managementView.CanLeave(decision)) return false;
            if (managementView.HasSaved)
            {
                try { RefreshLibraryAfterSave(); }
                catch (Exception e) { status.Text=e.Message; return false; }
            }
            RestoreFillingView();
            return true;
        }
        private void RefreshLibraryAfterSave()
        {
            string previousGroup = group;
            string presetId = presetChoice.SelectedIndex >= 0 && presetChoice.SelectedIndex < visiblePresets.Count ? visiblePresets[presetChoice.SelectedIndex].id : null;
            if (current != null)
            {
                drafts[current] = values.ToDictionary(pair => pair.Key, pair => pair.Value.Text);
                previews[current] = preview.Text;
            }
            var previous = templates.ToArray(); var previousInputs = drafts.ToDictionary(pair => pair.Key, pair => new Dictionary<string, string>(pair.Value));
            var previousPreviews = new Dictionary<PromptTemplate, string>(previews); var previousCurrent = current;
            var definitions = workflowStore.Load();
            string preferred = managedWorkflow == null ? group : managedWorkflow.name;
            var workflow = definitions.FirstOrDefault(w => w.name == preferred) ?? definitions.FirstOrDefault();
            var next = workflow == null ? new List<PromptTemplate>() : workflowStore.Templates(definitions).Where(t => t.Tags.Contains(workflow.name)).ToList();
            current = null; templates.Clear(); templates.AddRange(next); workflowTemplates.Clear();
            group = workflow == null ? "FlowLaunch" : workflow.name; projectPath = workflow == null ? workflowStore.Root : workflowStore.DirectoryFor(workflow);
            workflowTemplates[group]=new List<PromptTemplate>(templates);ReloadWorkflows();
            LoadDeliveryTargets();
            foreach (var template in next)
            {
                var old = previous.FirstOrDefault(t => t.SourceId != null ? t.SourceId == template.SourceId : t.Name == template.Name);
                Dictionary<string, string> input; string saved;
                if (old == null || !previousInputs.TryGetValue(old, out input)) continue;
                drafts[template] = new Dictionary<string, string>(input);
                string generated = Expand(old.Content, input, clipboard, now, old.Variables).Replace("\r\n", "\n").Replace("\n", "\r\n");
                if (old.Content.Replace("\r\n", "\n") == template.Content.Replace("\r\n", "\n") && previousPreviews.TryGetValue(old, out saved) && saved != generated) previews[template] = saved;
            }
            Filter(templateSearch.Text);
            var selected = previousCurrent == null ? null : next.FirstOrDefault(t => previousCurrent.SourceId != null ? t.SourceId == previousCurrent.SourceId : t.Name == previousCurrent.Name);
            if (selected != null)
            {
                if (!list.Items.Contains(selected)) templateSearch.Text = "";
                list.SelectedItem = selected;
            }
            if (presetId != null && previousGroup == group && previousCurrent != null && current != null && previousCurrent.SourceId == current.SourceId) ReloadPresets(presetId);
            status.Text = "";
        }
        private void RestoreFillingView()
        {
            using (FlowTheme.BatchLayout(this))
            {
                if (managementView != null && !managementView.IsDisposed) managementView.Dispose();
                if (managementHost != null) managementHost.Hide();
                managementView = null; managedWorkflow = null;
                if (fillingVisibility != null) foreach (var pair in fillingVisibility) if (!pair.Key.IsDisposed) pair.Key.Visible = pair.Value;
                fillingVisibility = null;
                back.Visible=false; Text = "FlowLaunch · 启流 · " + group; AccessibleName = Text;
                PerformLayout(); Invalidate(); preview.Focus();
            }
        }

        private void ToggleSettings()
        {
            settings.Visible = !settings.Visible; tuning.Text = "⚙  设置";
            if (settings.Visible) settings.BringToFront();
        }
        protected override CreateParams CreateParams
        {
            get { var parameters = base.CreateParams; parameters.ExStyle |= 0x02000000; return parameters; }
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if(!built || disposingComposer || Disposing || IsDisposed || ClientSize.Width<P(400))return;
            int width=ClientSize.Width,height=ClientSize.Height,left=P(244),contentWidth=width-left-P(22);
            bool narrow=width<P(1160);int footerHeight=P(narrow?136:102),footerTop=height-footerHeight;
            if(managementHost!=null)managementHost.Bounds=new Rectangle(P(1),P(116),width-P(2),height-P(117));
            minimize.Bounds=new Rectangle(width-P(122),P(3),P(36),P(28));maximize.Bounds=new Rectangle(width-P(84),P(3),P(36),P(28));close.Bounds=new Rectangle(width-P(46),P(3),P(36),P(28));
            back.Bounds=new Rectangle(width-P(176),P(58),P(154),P(32));
            searchFrame.Bounds=new Rectangle(P(16),P(124),P(192),P(34));
            workflows.Bounds=new Rectangle(P(12),P(198),P(204),Math.Max(P(80),height-P(304)));
            manager.Bounds=new Rectangle(P(16),height-P(91),P(192),P(34));tuning.Bounds=new Rectangle(P(16),height-P(50),P(192),P(34));
            list.Bounds=new Rectangle(left,P(117),Math.Max(P(160),contentWidth-P(175)),P(list.Items.Count*150>Math.Max(160,(contentWidth-P(175))/FlowTheme.Scale)?56:42));list.ItemHeight=P(38);list.ColumnWidth=P(150);
            templateSearchFrame.Bounds=new Rectangle(width-P(177),P(120),P(155),P(32));
            int bodyHeight=footerTop-P(176)-P(14),inputHeight=MeasureFields(Math.Max(1,contentWidth-P(40))).Height;
            int desired=P(84)+inputHeight,previewReserve=P(166);
            int topHeight=Math.Min(Math.Max(P(168),desired),Math.Max(P(168),bodyHeight-previewReserve-P(16)));
            taskCard.Bounds=new Rectangle(left,P(176),contentWidth,topHeight);
            int toolY=P(15),toolH=P(30);
            presetDelete.Bounds=new Rectangle(taskCard.Width-P(58),toolY,P(42),toolH);
            presetUpdate.Bounds=new Rectangle(presetDelete.Left-P(54),toolY,P(48),toolH);presetUpdate.Text="更新";
            presetSave.Bounds=new Rectangle(presetUpdate.Left-P(90),toolY,P(84),toolH);
            int presetWidth=Math.Min(P(180),Math.Max(P(120),taskCard.Width-P(550)));
            presetChoice.Bounds=new Rectangle(presetSave.Left-presetWidth-P(8),toolY,presetWidth,toolH);
            int fieldsTop=P(68);fields.Bounds=new Rectangle(P(20),fieldsTop,contentWidth-P(40),Math.Max(P(40),topHeight-fieldsTop-P(16)));
            previewCard.Bounds=new Rectangle(left,taskCard.Bottom+P(16),contentWidth,Math.Max(P(145),bodyHeight-topHeight-P(16)));
            previewEdit.Bounds=new Rectangle(contentWidth-P(112),P(15),P(94),P(30));previewEdit.Text="展开编辑";
            drag.Bounds=new Rectangle(previewEdit.Left-P(88),P(15),P(80),P(30));
            preview.Bounds=new Rectangle(P(32),P(74),contentWidth-P(64),Math.Max(P(45),previewCard.Height-P(100)));
            int targetY=footerTop+P(32),actionY=narrow?footerTop+P(74):targetY;
            deliveryLabel.Bounds=new Rectangle(left,footerTop+P(8),P(120),P(20));
            deliveryClient.Bounds=new Rectangle(left,targetY,P(122),P(32));
            deliveryProject.Bounds=new Rectangle(deliveryClient.Right+P(12),targetY,P(152),P(32));
            clientSettings.Bounds=new Rectangle(deliveryProject.Right+P(10),targetY,P(104),P(32));
            paste.Bounds=new Rectangle(width-P(166),actionY,P(144),P(36));submit.Bounds=new Rectangle(paste.Left-P(146),actionY,P(136),P(36));copy.Bounds=new Rectangle(submit.Left-P(78),actionY,P(68),P(36));
            status.Bounds=new Rectangle(left,height-P(26),Math.Max(P(100),contentWidth-P(10)),P(16));status.TextAlign=ContentAlignment.MiddleLeft;
            settings.Bounds=new Rectangle(P(16),tuning.Top-P(238),P(192),P(230));
            for(int i=0;i<3;i++) {
                settings.Controls[i+3].Bounds=new Rectangle(P(16),P(14+i*68),settings.Width-P(32),P(22));
                settings.Controls[i].Bounds=new Rectangle(P(16),P(38+i*68),settings.Width-P(32),P(34));
            }
            LayoutFields();
            LayoutInlinePage();
            if(settings.Visible && ActiveInlinePage==null)settings.BringToFront();
            if(Width>0 && Height>0){Region old=Region;using(var path=FlowTheme.Round(new RectangleF(0,0,Width,Height),WindowState==FormWindowState.Maximized?0:P(9)))Region=new Region(path);if(old!=null)old.Dispose();}
        }
        private sealed class FieldPlacement
        {
            internal int Index;
            internal bool Stacked;
            internal Rectangle Label, Input;
        }
        private sealed class FieldLayout
        {
            internal int Width, Height;
            internal readonly List<FieldPlacement> Items = new List<FieldPlacement>();
        }
        private int LabelWidth(int index)
        {
            var label = fieldLabels[index];
            return TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width + P(6);
        }
        private static int WrappedLabelHeight(Label label, int width)
        {
            // Measure the rendered text independently of the label's previous bounds;
            // resizing must not alternate between wrapping measurements and add a bar.
            using (var graphics = Graphics.FromHwnd(IntPtr.Zero))
                return Math.Max(P(20), (int)Math.Ceiling(graphics.MeasureString(label.Text, label.Font, Math.Max(1, width - P(4))).Height));
        }
        private FieldLayout MeasureFields(int width)
        {
            var result = new FieldLayout { Width=width };
            int gap=P(20), rowGap=P(10), y=0;
            bool columns=width>=P(700);
            int cellWidth=(width-gap)/2;
            Func<int,bool> pairable=i=>i<fieldFrames.Count && !fieldFrames[i].Editor.Multiline && LabelWidth(i)<=cellWidth;
            for(int i=0;i<fieldFrames.Count;) {
                bool pair=columns && pairable(i) && pairable(i+1);
                int count=pair?2:1, labelHeight=0;
                for(int side=0;side<count;side++)labelHeight=Math.Max(labelHeight,WrappedLabelHeight(fieldLabels[i+side],pair?cellWidth:width));
                int rowHeight=0;
                for(int side=0;side<count;side++) {
                    int index=i+side,left=side*(cellWidth+gap),w=pair?(side==0?cellWidth:width-left):width;
                    int inputHeight=P(fieldFrames[index].Editor.Multiline?54:36);
                    var item=new FieldPlacement {Index=index,Stacked=true,Label=new Rectangle(left,y,w,labelHeight),Input=new Rectangle(left,y+labelHeight+P(6),w,inputHeight)};
                    result.Items.Add(item);rowHeight=Math.Max(rowHeight,item.Input.Bottom-y);
                }
                i+=count;y+=rowHeight+rowGap;
            }
            result.Height=Math.Max(0,y-rowGap);return result;
        }
        private void LayoutFields()
        {
            if (layingOutFields) return;
            layingOutFields = true;
            try
            {
                int bodyWidth = Math.Max(1, fields.Width);
                var layout = MeasureFields(bodyWidth);
                if (layout.Height > fields.Height)
                    layout = MeasureFields(Math.Max(1, bodyWidth - SystemInformation.VerticalScrollBarWidth - P(6)));
                fieldBody.SuspendLayout();
                foreach (var item in layout.Items)
                {
                    fieldLabels[item.Index].TextAlign = item.Stacked ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft;
                    fieldLabels[item.Index].Bounds = item.Label;
                    fieldFrames[item.Index].Bounds = item.Input;
                }
                fieldBody.Size = new Size(layout.Width, Math.Max(P(40), layout.Height));
                fields.AutoScrollMinSize = new Size(0, fieldBody.Height);
                fieldBody.ResumeLayout();
                fields.PerformLayout();
            }
            finally { layingOutFields = false; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if(disposingComposer || Disposing || IsDisposed)return;
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(FlowTheme.Background);
            bool fillingChrome=managementView==null;
            using(var sidebar=new SolidBrush(FlowTheme.Sidebar))g.FillRectangle(sidebar,P(1),P(32),P(223),Height-P(33));
            bool narrow=ClientSize.Width<P(1160);int footerTop=Height-P(narrow?136:102);
            if(fillingChrome && ActiveInlinePage==null)using(var white=new SolidBrush(FlowTheme.Panel))g.FillRectangle(white,P(225),footerTop,Width-P(226),Height-footerTop-P(1));
            using(var pen=new Pen(FlowTheme.Divider)) {
                g.DrawLine(pen,P(224),P(32),P(224),Height-P(1));g.DrawLine(pen,P(1),P(32),Width-P(1),P(32));
                {g.DrawLine(pen,P(16),P(112),P(208),P(112));g.DrawLine(pen,P(16),Height-P(104),P(208),Height-P(104));}
                if(fillingChrome && ActiveInlinePage==null){g.DrawLine(pen,P(244),P(160),Width-P(22),P(160));g.DrawLine(pen,P(225),footerTop,Width-P(1),footerTop);}
            }
            FlowTheme.Crest(g,crest,new RectangleF(P(9),P(6),P(20),P(20)));
            using(var font=FlowTheme.Font(8.5f))FlowTheme.Text(g,"FlowLaunch · 启流",font,FlowTheme.Ink,new Rectangle(P(34),P(2),P(260),P(28)),ContentAlignment.MiddleLeft);
            FlowTheme.Crest(g,crest,new RectangleF(P(17),P(53),P(38),P(43)));
            using(var font=FlowTheme.Font(11,FontStyle.Bold))FlowTheme.Text(g,"FlowLaunch",font,FlowTheme.Ink,new Rectangle(P(60),P(55),P(145),P(24)),ContentAlignment.MiddleLeft);
            using(var font=FlowTheme.Font(8.5f)){FlowTheme.Text(g,"启流",font,FlowTheme.Muted,new Rectangle(P(61),P(79),P(76),P(20)),ContentAlignment.MiddleLeft);FlowTheme.Text(g,"v"+PromptToolProgram.Version,font,FlowTheme.Muted,new Rectangle(P(150),P(81),P(60),P(18)),ContentAlignment.MiddleRight);FlowTheme.Text(g,"我的工作流",font,FlowTheme.Muted,new Rectangle(P(22),P(169),P(130),P(26)),ContentAlignment.MiddleLeft);}
            if(managementView==null && ActiveInlinePage==null) {
                using(var font=FlowTheme.Font(14,FontStyle.Bold))FlowTheme.Text(g,group,font,FlowTheme.Ink,new Rectangle(P(244),P(56),Math.Max(P(100),Width-P(280)),P(30)),ContentAlignment.MiddleLeft);
                using(var font=FlowTheme.Font(9))FlowTheme.Text(g,"准备好参数，开始下一次探索",font,FlowTheme.Muted,new Rectangle(P(244),P(91),Width-P(280),P(25)),ContentAlignment.MiddleLeft);
                using(var font=FlowTheme.Font(8.5f)){
                    FlowTheme.Text(g,"目标项目",font,FlowTheme.Muted,new Rectangle(deliveryProject.Left,footerTop+P(8),P(140),P(20)),ContentAlignment.MiddleLeft);
                    FlowTheme.Text(g,outputIssue ?? "请先检查预览内容",font,outputIssue == null ? FlowTheme.Muted : FlowTheme.Danger,new Rectangle(copy.Left,narrow?footerTop+P(8):copy.Top-P(25),Width-copy.Left-P(22),P(20)),ContentAlignment.MiddleRight);
                }
            }
            if(ActiveInlinePage!=null)using(var titleFont=FlowTheme.Font(14,FontStyle.Bold))FlowTheme.Text(g,ActiveInlinePage.Text.Replace("FlowLaunch · 启流 · ","").Replace("FlowLaunch · ",""),titleFont,FlowTheme.Ink,new Rectangle(P(244),P(56),Width-P(280),P(42)),ContentAlignment.MiddleLeft);
            if(managementView!=null && ActiveInlinePage==null)using(var font=FlowTheme.Font(13,FontStyle.Bold))FlowTheme.Text(g,"工作流与提示词管理",font,FlowTheme.Ink,new Rectangle(P(244),P(56),Width-P(280),P(30)),ContentAlignment.MiddleLeft);
            if(managementView!=null && ActiveInlinePage==null)using(var font=FlowTheme.Font(9))FlowTheme.Text(g,"选择工作流与模板，编辑后保存",font,FlowTheme.Muted,new Rectangle(P(244),P(91),Width-P(280),P(25)),ContentAlignment.MiddleLeft);
            using(var path=FlowTheme.Round(new RectangleF(0,0,Width-1f,Height-1f),P(9)))using(var pen=new Pen(FlowTheme.WindowBorder))g.DrawPath(pen,path);
            base.OnPaint(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < P(32)) { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Y < P(32)) ToggleMaximize(); base.OnMouseDoubleClick(e); }
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x84 || WindowState == FormWindowState.Maximized) return;
            long value = message.LParam.ToInt64();
            Point point = PointToClient(new Point(unchecked((short)(value & 0xffff)), unchecked((short)((value >> 16) & 0xffff))));
            int border = P(7); bool left = point.X < border, right = point.X >= Width - border, top = point.Y < border, bottom = point.Y >= Height - border;
            if (left && top) message.Result = new IntPtr(13); else if (right && top) message.Result = new IntPtr(14);
            else if (left && bottom) message.Result = new IntPtr(16); else if (right && bottom) message.Result = new IntPtr(17);
            else if (left) message.Result = new IntPtr(10); else if (right) message.Result = new IntPtr(11);
            else if (top) message.Result = new IntPtr(12); else if (bottom) message.Result = new IntPtr(15);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (ActiveInlinePage!=null) {
                if(e.KeyCode==Keys.Escape){CloseInlinePage(DialogResult.Cancel);e.SuppressKeyPress=true;}
                else if(e.Control && e.KeyCode==Keys.Enter && ActiveInlinePage is PreviewEditor){CloseInlinePage(DialogResult.OK);e.SuppressKeyPress=true;}
                base.OnKeyDown(e);return;
            }
            if (managementView != null)
            {
                if (e.KeyCode == Keys.Escape) { ReturnToFilling(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.S) { if (managementView.SaveAll()) ReturnToFilling(); e.SuppressKeyPress = true; }
                else if (e.Control && e.KeyCode == Keys.Enter) e.SuppressKeyPress = true;
                base.OnKeyDown(e); return;
            }
            if (e.KeyCode == Keys.Escape) { if (settings.Visible) ToggleSettings(); else Close(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.Enter) { paste.PerformClick(); e.SuppressKeyPress = true; }
            base.OnKeyDown(e);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClosing && managementView!=null && managementView.HasUnsavedChanges) {
                e.Cancel=true;
                AskBeforeLeaving(answer=>{if(managementView.CanLeave(answer)){allowClosing=true;Close();}});
            }
            base.OnFormClosing(e);
        }
        private void Filter(string query)
        {
            using (FlowTheme.BatchLayout(this))
            {
                SelectTemplate(null); list.Items.Clear();
                foreach (PromptTemplate t in templates.Where(t => t.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 || t.Content.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)) list.Items.Add(t);
                if (list.Items.Count > 0) list.SelectedIndex = 0;
                else
                {
                    taskCard.Detail = templates.Count == 0 ? "暂无提示词，请先新增" : "未找到匹配模板";
                    if (templates.Count == 0) status.Text = "暂无提示词。点击左下角“管理工作流”即可新增。";
                }
            }
        }

        private void SelectTemplate(PromptTemplate template)
        {
            using (FlowTheme.BatchLayout(this, fields, fieldBody))
            {
                consumed = false;
                if (current != null)
                {
                    drafts[current] = values.ToDictionary(v => v.Key, v => v.Value.Text);
                    previews[current] = preview.Text;
                }
                current = template; values.Clear(); selectors.Clear(); fieldLabels.Clear(); fieldFrames.Clear();
                foreach (Control control in fieldBody.Controls.Cast<Control>().ToArray()) control.Dispose();
                fields.AutoScrollPosition = Point.Empty; fields.AutoScrollMinSize = Size.Empty;
                if (template == null) { rendering = true; preview.Clear(); rendering = false; RefreshOutputState(); ReloadPresets(null); presetChoice.Visible = presetSave.Visible = presetUpdate.Visible = presetDelete.Visible = false; taskCard.Title = "请选择模板"; taskCard.Detail = ""; taskCard.Invalidate(); PerformLayout(); return; }
                updatingChoices = true;
                foreach (string name in Variables.Matches(template.Content).Cast<Match>().Select(m => m.Groups[1].Value.Trim()).Distinct())
                {
                    if (name == "clipboard" || name == "date" || name == "time") continue;
                    Label label = new FlowFieldLabel { Text = name, Font = FlowTheme.Font(9.5f), ForeColor = FlowTheme.Secondary, TextAlign = ContentAlignment.MiddleLeft,
                        AutoEllipsis = false, UseMnemonic = false, UseCompatibleTextRendering = true, BackColor = Color.Transparent, Margin = Padding.Empty, AccessibleName = name };
                    TextBox editor = new TextBox { Multiline = Regex.IsMatch(name, "输入|目标|要求|约束|证据|记录|描述|内容|交接|疑问|原文|正文|文本"), AcceptsReturn = true, AccessibleName = name };
                    FlowTheme.Cue(editor, "填写" + name);
                    if (editor.Multiline) editor.ScrollBars = ScrollBars.Vertical;
                    Dictionary<string, string> draft;
                    bool hasDraft = drafts.TryGetValue(template, out draft) && draft.ContainsKey(name);
                    if (hasDraft) editor.Text = draft[name];
                    FlowInput frame = new FlowInput(editor);
                    VariableDefinition definition;
                    if (template.Variables != null && template.Variables.TryGetValue(name, out definition))
                    {
                        if (definition.optional) label.Text = name + "（选填）";
                        if (definition.IsSelect)
                        {
                            editor.Multiline = false; editor.Visible = false;
                            FlowSelect choice = new FlowSelect { Font = editor.Font, AccessibleName = name };
                            choice.Items.AddRange(SelectOptions(definition, definition.options ?? new string[0]).Cast<object>().ToArray());
                            string value = hasDraft ? editor.Text : definition.@default ?? (definition.optional ? "" : null);
                            choice.SelectedIndex = value == null ? -1 : choice.Items.IndexOf(value);
                            editor.Text = choice.SelectedItem as string ?? "";
                            choice.SelectedIndexChanged += delegate { editor.Text = choice.SelectedItem as string ?? ""; };
                            editor.TextChanged += delegate { if ((choice.SelectedItem as string ?? "") != editor.Text) choice.SelectedIndex = choice.Items.IndexOf(editor.Text); };
                            frame.Controls.Add(choice); choice.BringToFront();
                            frame.SizeChanged += delegate { choice.Bounds = frame.ClientRectangle; };
                            selectors[name] = choice;
                        }
                        else if (!hasDraft && editor.Text.Length == 0 && definition.@default != null) editor.Text = definition.@default;
                    }
                    fieldLabels.Add(label); fieldFrames.Add(frame); values[name] = editor;
                    editor.TextChanged += delegate { if (!updatingChoices) { RefreshDependentChoices(name); Render(); } };
                    fieldBody.Controls.Add(label); fieldBody.Controls.Add(frame); tips.SetToolTip(label, name);
                }
                if (values.Count == 0) fieldBody.Controls.Add(new Label { Text = "此模板无需填写变量，可直接预览或投递。", AutoSize = true, ForeColor = FlowTheme.Muted, Location = new Point(0, P(12)) });
                updatingChoices = false; RefreshDependentChoices(null);
                presetChoice.Visible = presetSave.Visible = presetUpdate.Visible = presetDelete.Visible = values.Count > 0;
                PerformLayout(); LayoutFields(); Render();
                string saved;
                Dictionary<string, string> savedInputs;
                bool inputsUnchanged = !drafts.TryGetValue(template, out savedInputs) || savedInputs.All(pair => values.ContainsKey(pair.Key) && values[pair.Key].Text == pair.Value);
                if (inputsUnchanged && previews.TryGetValue(template, out saved)) { rendering = true; preview.Text = saved; rendering = false; RefreshOutputState(); }
                ReloadPresets(null);
            }
        }

        private string PresetKey { get { return current == null ? null : current.SourceId ?? ("name:" + current.Name); } }
        private void ReloadPresets(string selectedId)
        {
            loadingPresets = true;
            try
            {
                visiblePresets = current == null ? new List<FillingPreset>() : presetStore.List(group, PresetKey);
                var selected = visiblePresets.FirstOrDefault(item => item.id == selectedId);
                presetChoice.Placeholder = visiblePresets.Count == 0 ? "暂无填写预设" : "选择填写预设";
                presetChoice.ReplaceItems(visiblePresets.Select(item => item.name).ToArray(), selected == null ? null : selected.name);
                tips.SetToolTip(presetChoice, selected == null ? "选择预设，快速填写当前提示词" : selected.name);
                presetChoice.Enabled = visiblePresets.Count > 0;
                presetSave.Enabled = current != null && values.Count > 0;
                presetUpdate.Enabled = presetDelete.Enabled = selected != null;
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                visiblePresets.Clear(); presetChoice.ReplaceItems(new string[0], null);
                presetChoice.Enabled = presetSave.Enabled = presetUpdate.Enabled = presetDelete.Enabled = false; status.Text = e.Message;
            }
            finally { loadingPresets = false; }
        }
        private void SavePreset()
        {
            if (current == null || delivering) return;
            try
            {
                SaveFillingPreset();
            }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw; status.Text = e.Message; }
        }
        private string FillingPresetName()
        {
            string name = string.Join("/", VariableDefinition.Names(current.Content).Where(key => values.ContainsKey(key)).Select(key => Regex.Replace(values[key].Text.Trim(), @"\s+", " ")).Where(value => value.Length > 0));
            if (name.Length == 0) throw new ArgumentException("请至少填写或选择一项，再保存预设。");
            return name;
        }
        internal FillingPreset SaveFillingPreset()
        {
            if (current == null || delivering) throw new ArgumentException("请先选择提示词并填写内容。");
            var saved = presetStore.Save(group, PresetKey, FillingPresetName(), values.ToDictionary(pair => pair.Key, pair => pair.Value.Text));
            ReloadPresets(saved.id); status.Text = "已保存填写预设：" + saved.name;
            return saved;
        }
        private void UpdatePreset()
        {
            try { UpdateFillingPreset(); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException || e is ArgumentException)) throw;
                ReloadPresets(null); status.Text = e.Message;
            }
        }
        internal FillingPreset UpdateFillingPreset()
        {
            if (current == null || delivering || presetChoice.SelectedIndex < 0 || presetChoice.SelectedIndex >= visiblePresets.Count) throw new ArgumentException("请先选择要更新的预设。");
            var selected = visiblePresets[presetChoice.SelectedIndex];
            var saved = presetStore.Update(group, PresetKey, selected.id, FillingPresetName(), values.ToDictionary(pair => pair.Key, pair => pair.Value.Text));
            ReloadPresets(saved.id); status.Text = "已更新填写预设：" + saved.name;
            return saved;
        }
        private void DeletePreset()
        {
            if (delivering || presetChoice.SelectedIndex < 0 || presetChoice.SelectedIndex >= visiblePresets.Count) return;
            var preset = visiblePresets[presetChoice.SelectedIndex];
            InlinePages.Confirm(this,"删除填写预设","删除预设“"+preset.name+"”？当前填写内容会保留。",answer=> {
                if(answer!=DialogResult.Yes)return;
                try {DeleteFillingPreset(preset.id);}
                catch(Exception e){if(!(e is IOException || e is UnauthorizedAccessException))throw;status.Text=e.Message;}
            });
        }
        internal bool DeleteFillingPreset(string id)
        {
            if (current == null || delivering) return false;
            bool removed = presetStore.Delete(group, PresetKey, id);
            ReloadPresets(null); status.Text = removed ? "预设已删除，当前填写内容已保留。" : "预设已不存在，列表已刷新。";
            return removed;
        }
        private string PresetValue(string name, string requested)
        {
            VariableDefinition definition;
            if (current.Variables == null || !current.Variables.TryGetValue(name, out definition) || !definition.IsSelect) return requested;
            if (definition.optional && string.IsNullOrWhiteSpace(requested)) return "";
            string[] allowed = definition.AllowedOptions(values.ToDictionary(pair => pair.Key, pair => pair.Value.Text));
            return allowed.Contains(requested) ? requested : definition.@default != null && allowed.Contains(definition.@default) ? definition.@default : "";
        }
        internal void ApplyFillingPreset(string id)
        {
            if (current == null || delivering) return;
            var preset = presetStore.List(group, PresetKey).FirstOrDefault(item => item.id == id);
            if (preset == null) throw new IOException("预设已不存在，请重新选择。");
            var requested = values.Keys.ToDictionary(name => name, name =>
            {
                string value; VariableDefinition definition;
                if (preset.values.TryGetValue(name, out value)) return value;
                return current.Variables != null && current.Variables.TryGetValue(name, out definition) ? definition.@default ?? "" : "";
            });
            updatingChoices = true;
            try
            {
                foreach (var pair in values)
                {
                    VariableDefinition definition;
                    if (current.Variables != null && current.Variables.TryGetValue(pair.Key, out definition) && definition.depends_on != null) continue;
                    pair.Value.Text = PresetValue(pair.Key, requested[pair.Key]);
                }
            }
            finally { updatingChoices = false; }
            RefreshDependentChoices(null);
            updatingChoices = true;
            try
            {
                foreach (var pair in values)
                {
                    VariableDefinition definition;
                    if (current.Variables != null && current.Variables.TryGetValue(pair.Key, out definition) && definition.depends_on != null) pair.Value.Text = PresetValue(pair.Key, requested[pair.Key]);
                }
            }
            finally { updatingChoices = false; }
            consumed = false; Render(); previews[current] = preview.Text;
            tips.SetToolTip(presetChoice, preset.name);
            bool adjusted = preset.values.Any(pair => !values.ContainsKey(pair.Key) || values[pair.Key].Text != pair.Value);
            status.Text = "已套用预设：" + preset.name + (adjusted ? "（已按当前选项调整）" : "");
        }
        private void RefreshDependentChoices(string changedName)
        {
            if (updatingChoices || current == null || current.Variables == null) return;
            updatingChoices = true;
            try
            {
                var entered = values.ToDictionary(pair => pair.Key, pair => pair.Value.Text);
                foreach (var pair in selectors)
                {
                    VariableDefinition definition;
                    if (!current.Variables.TryGetValue(pair.Key, out definition) || definition.depends_on == null || (changedName != null && definition.depends_on != changedName)) continue;
                    string[] available = definition.AllowedOptions(entered);
                    string selected = values[pair.Key].Text;
                    if (!(definition.optional && string.IsNullOrWhiteSpace(selected)) && !available.Contains(selected) && definition.@default != null && available.Contains(definition.@default)) selected = definition.@default;
                    pair.Value.Placeholder = available.Length == 0 ? "请先选择" + definition.depends_on : "请选择";
                    pair.Value.ReplaceItems(SelectOptions(definition, available), selected);
                    pair.Value.Enabled = available.Length > 0;
                    values[pair.Key].Text = pair.Value.Text;
                }
            }
            finally { updatingChoices = false; }
        }
        private static string[] SelectOptions(VariableDefinition definition, string[] options)
        {
            return definition.optional ? new[] { "" }.Concat(options).ToArray() : options;
        }
        internal static string Expand(string source, IDictionary<string, string> vars, string clipboard, DateTime now)
        {
            return Expand(source, vars, clipboard, now, null);
        }
        internal static string Expand(string source, IDictionary<string, string> vars, string clipboard, DateTime now, IDictionary<string, VariableDefinition> definitions)
        {
            var omitted = new HashSet<string>((definitions ?? new Dictionary<string, VariableDefinition>()).Where(pair =>
            {
                string value; return pair.Value.optional && (!vars.TryGetValue(pair.Key, out value) || string.IsNullOrWhiteSpace(value));
            }).Select(pair => pair.Key));
            if (omitted.Count > 0)
            {
                var lines = new List<string>();
                foreach (string line in source.Replace("\r\n", "\n").Replace("\r", "\n").Split('\n'))
                {
                    string[] parts = Regex.Split(line, "([，,；;])"); var kept = new List<int>();
                    for (int i = 0; i < parts.Length; i += 2)
                    {
                        var names = Variables.Matches(parts[i]).Cast<Match>().Select(match => match.Groups[1].Value.Trim()).ToArray();
                        if (names.Length == 0 || !names.All(omitted.Contains)) kept.Add(i);
                    }
                    if (kept.Count == 0 || (kept.Count < (parts.Length + 1) / 2 && kept.All(i => Regex.IsMatch(parts[i], "^[。.!！？?\\s]*$")))) continue;
                    string cleaned = parts[kept[0]];
                    foreach (int i in kept.Skip(1)) cleaned += parts[i - 1] + parts[i];
                    var ending = Regex.Match(line, "[。.!！？?]\\s*$");
                    if (kept[kept.Count - 1] < parts.Length - 1 && ending.Success && !Regex.IsMatch(cleaned, "[。.!！？?]\\s*$")) cleaned = cleaned.TrimEnd() + ending.Value;
                    lines.Add(cleaned);
                }
                source = string.Join("\n", lines);
            }
            return Variables.Replace(source, match =>
            {
                string name = match.Groups[1].Value.Trim();
                if (name == "clipboard") return clipboard;
                if (name == "date") return now.ToString("yyyy-MM-dd");
                if (name == "time") return now.ToString("HH:mm:ss");
                string value; return vars.TryGetValue(name, out value) ? value : match.Value;
            });
        }
        private void Render()
        {
            if (current == null) return;
            rendering = true;
            preview.Text = Expand(current.Content, values.ToDictionary(v => v.Key, v => v.Value.Text), clipboard, now, current.Variables).Replace("\r\n", "\n").Replace("\n", "\r\n");
            rendering = false;
            // The inputs may change without changing the rendered preview.
            RefreshOutputState();
        }
        private string ValidateOutput(out int required, out int completed)
        {
            required = completed = 0;
            if (current == null) return "请先选择模板";
            var entered = values.ToDictionary(pair => pair.Key, pair => pair.Value.Text);
            var missing = new List<string>();
            foreach (var pair in entered)
            {
                VariableDefinition rule = null;
                if (current.Variables != null) current.Variables.TryGetValue(pair.Key, out rule);
                bool optional = rule != null && rule.optional;
                bool blank = string.IsNullOrWhiteSpace(pair.Value);
                if (optional && blank) continue;
                bool valid = !blank && (rule == null || !rule.IsSelect || rule.AllowedOptions(entered).Contains(pair.Value));
                if (!optional)
                {
                    required++;
                    if (valid) completed++;
                }
                if (!valid) missing.Add(pair.Key);
            }
            if (consumed) return "请检查上次投递结果，重新选择模板后再投递";
            if (missing.Count > 0)
                return "请补全：" + string.Join("、", missing.Take(2)) + (missing.Count > 2 ? "等 " + missing.Count + " 项" : "");
            return string.IsNullOrWhiteSpace(preview.Text) ? "请填写提示词内容" : null;
        }
        private void RefreshOutputState()
        {
            int required, completed;
            string issue = ValidateOutput(out required, out completed);
            if (current != null)
            {
                taskCard.Title = "任务参数" + (required == 0 ? "" : " · " + completed + "/" + required);
                taskCard.Detail = "";
                taskCard.Invalidate();
            }
            copy.Enabled = paste.Enabled = submit.Enabled = drag.Enabled = issue == null && !delivering;
            if (outputIssue != issue)
            {
                if (outputIssue != null && status.Text == outputIssue) status.Text = "";
                outputIssue = issue;
                Invalidate();
            }
        }
        private bool HasText()
        {
            if (delivering) return false;
            RefreshOutputState();
            if (outputIssue == null) return true;
            status.Text = outputIssue;
            return false;
        }
        private async Task Deliver(bool send)
        {
            if (!HasText()) return;
            delivering = true;
            string text = preview.Text, pasteCombo = pasteKey.Text, sendCombo = sendKey.Text;
            int wait = (int)delay.Value;
            var profile=deliveryClient.SelectedItem as ClientProfile;
            DeliveryProject project = null;
            ClientDeliveryTrace deliveryTrace=null;
            if(profile!=null) {
                try { project = ResolveDeliveryProject(); }
                catch(Exception error){delivering=false;status.Text=error.Message;return;}
            }
            Hide();
            try {
                if(profile!=null) {
                    deliveryTrace=new ClientDeliveryTrace(profile.id,send);
                    await ClientDelivery.Deliver(this,profile,project == null ? null : project.Path,text,pasteCombo,send,sendCombo,wait,project == null ? null : project.Name,deliveryTrace.Record);
                    deliveryTrace.Record("completed");
                }
                else
                await AgentDelivery.PickAndPaste(this, text, pasteCombo, send ? sendCombo : null, wait);
                consumed = true; Close();
            }
            catch (Exception e)
            {
                if(deliveryTrace!=null)deliveryTrace.Failed(e);
                DeliveryException failure = e as DeliveryException; consumed = failure != null && failure.OutputMayHaveStarted;
                if (!IsDisposed)
                {
                    status.Text = e.Message; Show(); Activate();
                    if (!(e is HandoffCancelled))
                        InlinePages.Show(this, new DeliveryNotice(profile == null ? "手动点选" : profile.displayName,
                            consumed ? "请先检查目标输入框" : "自动粘贴未完成", e.Message,
                            consumed ? "正文可能已经粘贴，请核对后再决定是否重试。" : "填写内容已保留。返回后可重新投递或复制正文。"));
                }
            }
            finally { delivering = false; if (!IsDisposed && !Disposing) RefreshOutputState(); }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !disposingComposer) {
                disposingComposer=true;
                try {base.Dispose(true);}finally{tips.Dispose();crest.Dispose();windowIcon.Dispose();}
            } else base.Dispose(disposing);
        }
    }

    internal sealed class PreviewEditor : Form
    {
        private readonly TextBox editor;
        internal string EditedText { get { return editor.Text; } }
        internal PreviewEditor(string text, int selectionStart = 0, string title = "FlowLaunch · 编辑完整提示词", string hint = "编辑完整正文，完成后回填预览。Ctrl+Enter 完成 · Esc 取消")
        {
            Text = title; AccessibleName = Text;
            FlowTheme.DarkWindow(this);
            BackColor = FlowTheme.Background; ForeColor = FlowTheme.Ink; Font = FlowTheme.Font(10);
            StartPosition = FormStartPosition.CenterParent; TopMost = false; KeyPreview = true;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(FlowTheme.P(1160), area.Width - 40), Math.Min(FlowTheme.P(900), area.Height - 50));
            MinimumSize = new Size(FlowTheme.P(640), FlowTheme.P(440));
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(FlowTheme.P(20)), ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(34)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(58)));
            Controls.Add(layout);
            layout.Controls.Add(new Label { Text = hint, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
            editor = new TextBox { Text = text, Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.None, Font = FlowTheme.Font(11), BackColor = FlowTheme.Input, ForeColor = FlowTheme.Ink,
                BorderStyle = BorderStyle.FixedSingle, AccessibleName = "完整提示词编辑区", MaxLength = 0 };
            var editingFrame = new FlowInput(editor) { Dock = DockStyle.Fill, Expandable = false, EditorPadding = new Padding(FlowTheme.P(16), FlowTheme.P(14), FlowTheme.P(16), FlowTheme.P(14)) };
            editor.Font = FlowTheme.Font(11); layout.Controls.Add(editingFrame);
            FlowScrollbars.Attach(editor);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, FlowTheme.P(12), 0, 0) };
            var apply = new FlowButton("完成编辑") { Primary = true, DialogResult = DialogResult.OK, Size = new Size(FlowTheme.P(130), FlowTheme.P(40)) };
            var cancel = new FlowButton("取消") { DialogResult = DialogResult.Cancel, Size = apply.Size };
            apply.Margin = cancel.Margin = new Padding(FlowTheme.P(12), 0, 0, 0);
            footer.Controls.Add(apply); footer.Controls.Add(cancel); layout.Controls.Add(footer);
            CancelButton = cancel;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DialogResult = DialogResult.OK; Close(); } };
            Shown += delegate { editor.Focus(); editor.SelectionStart = Math.Max(0, Math.Min(selectionStart, editor.TextLength)); editor.ScrollToCaret(); };
        }
        internal void SetReadOnly() { editor.ReadOnly=true; }
        internal void ConfigureInput(bool wordWrap, int maxLength)
        {
            editor.WordWrap = wordWrap; editor.ScrollBars = wordWrap ? ScrollBars.Vertical : ScrollBars.Both;
            editor.MaxLength = maxLength;
        }
    }
}
