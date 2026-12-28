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

namespace BrainResearchDock
{
    internal sealed class PromptComposer : Form
    {
        private readonly List<PromptTemplate> templates;
        private readonly ListBox list = new JanusTemplateList();
        private readonly Panel fields = new Panel { AutoScroll = true, BackColor = JanusTheme.Panel };
        private readonly Panel fieldBody = new Panel { BackColor = JanusTheme.Panel };
        private readonly TextBox preview = new TextBox();
        private readonly Label status = new Label();
        private readonly TextBox search = new TextBox();
        private readonly JanusInput searchFrame;
        private readonly JanusCard taskCard = new JanusCard { Title = "填写变量", HeaderDivider = false, ProgressHeader = true };
        private readonly JanusCard previewCard = new JanusCard { Title = "提示词预览", Parchment = true, PreviewHeader = true };
        private readonly JanusButton previewEdit;
        private readonly JanusCard settings = new JanusCard();
        private readonly FillingPresetStore presetStore;
        private readonly JanusSelect presetChoice = new JanusSelect { AccessibleName = "填写预设", Placeholder = "选择填写预设" };
        private readonly JanusButton presetSave, presetUpdate, presetDelete;
        private List<FillingPreset> visiblePresets = new List<FillingPreset>();
        private bool loadingPresets;
        private readonly JanusSelect pasteKey = new JanusSelect(), sendKey = new JanusSelect();
        private readonly NumericUpDown delay = new NumericUpDown();
        private readonly JanusSelect deliveryClient = new JanusSelect { AccessibleName="投递客户端",Placeholder="选择客户端" };
        private readonly JanusSelect deliveryProject = new JanusSelect { AccessibleName="目标项目",Placeholder="选择项目" };
        private readonly JanusButton clientSettings = new JanusButton("客户端设置") { Outline=true };
        private readonly Label deliveryLabel = new Label { Text="投递目标",TextAlign=ContentAlignment.MiddleLeft,ForeColor=JanusTheme.Muted };
        private List<ClientProfile> clientProfiles;
        private readonly Dictionary<string, TextBox> values = new Dictionary<string, TextBox>();
        private readonly Dictionary<string, JanusSelect> selectors = new Dictionary<string, JanusSelect>();
        private readonly List<Label> fieldLabels = new List<Label>();
        private readonly List<JanusInput> fieldFrames = new List<JanusInput>();
        private readonly Dictionary<PromptTemplate, Dictionary<string, string>> drafts = new Dictionary<PromptTemplate, Dictionary<string, string>>();
        private readonly Dictionary<PromptTemplate, string> previews = new Dictionary<PromptTemplate, string>();
        private readonly Image crest;
        private string group;
        private readonly string clipboard;
        private readonly WorkflowStore workflowStore;
        private WorkflowManager managementView;
        private Panel managementHost;
        private Dictionary<Control, bool> fillingVisibility;
        private PromptWorkflows.WorkflowDefinition managedWorkflow;
        private string projectPath;
        private readonly DateTime now = DateTime.Now;
        private readonly JanusButton back, minimize, maximize, close, manager, tuning, drag, copy, paste, submit;
        private readonly ToolTip tips = new ToolTip();
        private PromptTemplate current;
        private bool delivering, consumed, rendering, built, layingOutFields, updatingChoices, editingPreview;
        private bool disposingComposer;
        internal event EventHandler BackRequested;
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
            crest = JanusTheme.LoadCrest();
            try { clipboard = Clipboard.ContainsText() ? Clipboard.GetText() : ""; } catch (ExternalException) { clipboard = ""; }
            Text = "JANUS · " + group + " · 工作流提示词"; AccessibleName = Text;
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None;
            Size = new Size(P(1120), P(820)); MinimumSize = new Size(P(960), P(720));
            StartPosition = FormStartPosition.CenterScreen; Font = JanusTheme.Font(10);
            BackColor = JanusTheme.Background; ForeColor = JanusTheme.Ink; TopMost = false; KeyPreview = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);

            back = Button("返回工作流", delegate { if (delivering) return; if (managementView != null) { ReturnToFilling(); return; } if (BackRequested != null) BackRequested(this, EventArgs.Empty); else Close(); });
            back.Quiet = true;
            back.Outline = true;
            minimize = Button("—", delegate { WindowState = FormWindowState.Minimized; }); minimize.Quiet = true;
            maximize = Button("□", delegate { ToggleMaximize(); }); maximize.Quiet = true;
            close = Button("×", delegate { Close(); }); close.Quiet = true; close.Font = JanusTheme.Font(17);
            close.Danger = true;
            foreach (JanusButton button in new[] { minimize, maximize, close }) button.Caption = true;
            minimize.AccessibleName = "最小化"; maximize.AccessibleName = "最大化或还原"; close.AccessibleName = "关闭";
            manager = Button("⚙  管理工作流与提示词", delegate { ManageLibrary(); }); manager.Quiet = true;
            manager.Font = JanusTheme.Font(9);
            manager.Outline = true;
            manager.Surface = JanusTheme.Panel;
            tuning = Button("⌄  粘贴与发送设置", delegate { ToggleSettings(); }); tuning.Quiet = true;
            tuning.Outline = true;
            drag = new JanusButton("↓  拖入 Agent") { Quiet = true };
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
            tips.SetToolTip(back, "返回工作流轮盘");

            search.AccessibleName = "搜索模板";
            searchFrame = new JanusInput(search) { Search = true }; Controls.Add(searchFrame);
            JanusTheme.Cue(search, "搜索模板");
            search.TextChanged += delegate { Filter(search.Text); };
            list.AccessibleName = "提示词模板";
            list.SelectedIndexChanged += delegate { SelectTemplate(list.SelectedItem as PromptTemplate); };
            Controls.Add(list);
            fields.AccessibleName = "模板变量"; JanusTheme.Dark(fields);
            fields.SizeChanged += delegate { LayoutFields(); };
            fields.Controls.Add(fieldBody);
            taskCard.Controls.Add(fields); Controls.Add(taskCard);
            presetSave = Button("保存预设", delegate { SavePreset(); });
            presetUpdate = Button("更新预设", delegate { UpdatePreset(); });
            presetDelete = Button("删除", delegate { DeletePreset(); });
            presetDelete.Danger = true;
            presetSave.Quiet = presetUpdate.Quiet = presetDelete.Quiet = true;
            presetSave.AccentOutline = true; presetUpdate.Outline = presetDelete.Outline = true;
            presetChoice.Font = JanusTheme.Font(9); presetSave.Font = presetUpdate.Font = presetDelete.Font = JanusTheme.Font(9);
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
            preview.BorderStyle = BorderStyle.None; preview.BackColor = JanusTheme.Input; preview.ForeColor = JanusTheme.Ink;
            preview.Font = JanusTheme.Font(10.5f); preview.AccessibleName = "完整提示词预览，点击展开编辑";
            JanusScrollbars.Attach(preview);
            preview.ReadOnly = true; preview.Cursor = Cursors.Hand;
            preview.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) EditPreview(); };
            preview.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.F2) { e.SuppressKeyPress = true; EditPreview(); } };
            previewCard.MouseClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) EditPreview(); };
            tips.SetToolTip(preview, "点击展开大窗口编辑；Enter / F2 也可打开");
            preview.TextChanged += delegate
            {
                if (!rendering && current != null) previews[current] = preview.Text;
                copy.Enabled = paste.Enabled = submit.Enabled = drag.Enabled = current != null && !string.IsNullOrWhiteSpace(preview.Text);
                previewCard.Detail = preview.Text.Length + " 字符 · 点击展开编辑"; previewCard.Invalidate();
            };
            previewCard.Controls.Add(preview); Controls.Add(previewCard);
            previewEdit = new JanusButton("点击展开编辑") { Quiet = true, Outline = true, Font = JanusTheme.Font(9), AccessibleName = "展开完整提示词编辑" };
            previewEdit.Click += delegate { EditPreview(); }; previewCard.Controls.Add(previewEdit);
            status.Font = JanusTheme.Font(9); status.ForeColor = JanusTheme.Muted; status.TextAlign = ContentAlignment.MiddleRight; status.BackColor = Color.Transparent;
            status.Text = "点击粘贴后，再选择目标输入框"; Controls.Add(status);
            foreach(Control control in new Control[]{deliveryLabel,deliveryClient,deliveryProject,clientSettings})Controls.Add(control);
            LoadDeliveryTargets();
            deliveryClient.SelectedIndexChanged+=delegate {
                var profile=deliveryClient.SelectedItem as ClientProfile;
                deliveryProject.Enabled=profile!=null;
                if(profile!=null && sendKey.Items.Contains(profile.sendKey))sendKey.Text=profile.sendKey;
                status.Text=profile==null?"点击粘贴后，再选择目标输入框":"将打开目标项目的新会话；无法确认项目时等待选择，冷启动仅粘贴";
            };
            clientSettings.Click+=delegate {
                if(delivering)return;
                try { using(var editor=new ClientSettingsDialog(ClientProfileStore.Default.Load()))if(editor.ShowDialog(this)==DialogResult.OK)LoadDeliveryTargets(); }
                catch(Exception error){status.Text=error.Message;}
            };
            tips.SetToolTip(deliveryClient,"手动点选保留原有行为；选择客户端后，自动发现、唤起并进入项目选择流程。");
            tips.SetToolTip(deliveryProject,"项目来自 JANUS 工作流目录；不会把目录说明附加到提示词正文。");

            pasteKey.Items.AddRange(new object[] { "Ctrl+V", "Ctrl+Shift+V", "Shift+Insert" }); pasteKey.SelectedIndex = 0;
            sendKey.Items.AddRange(new object[] { "Enter", "Ctrl+Enter", "Shift+Enter", "Alt+Enter" }); sendKey.SelectedIndex = 0;
            delay.Minimum = 100; delay.Maximum = 3000; delay.Increment = 100; delay.Value = 500;
            foreach (Control control in new Control[] { pasteKey, sendKey, delay })
            {
                control.BackColor = JanusTheme.Input; control.ForeColor = JanusTheme.Ink; control.Font = JanusTheme.Font(9.5f);
                JanusTheme.Dark(control); settings.Controls.Add(control);
            }
            foreach (string text in new[] { "粘贴按键", "发送按键", "发送前等待 · ms" })
                settings.Controls.Add(new Label { Text = text, Font = JanusTheme.Font(9), ForeColor = JanusTheme.Muted, AutoSize = false });
            settings.Visible = false; Controls.Add(settings);
            Shown += delegate { Control first = fieldFrames.SelectMany(frame => frame.Controls.Cast<Control>()).FirstOrDefault(control => !(control is JanusButton) && control.Visible && control.CanSelect); if (first != null) first.Focus(); else preview.Focus(); };
            built = true; Filter(""); PerformLayout();
        }
        private static int P(int value) { return JanusTheme.P(value); }
        private void LoadDeliveryTargets()
        {
            string selected=(deliveryClient.SelectedItem as ClientProfile)==null?null:((ClientProfile)deliveryClient.SelectedItem).id;
            deliveryClient.SelectedIndex=-1;deliveryClient.Items.Clear();deliveryClient.Items.Add("手动点选输入框");
            try { clientProfiles=ClientProfileStore.Default.Load();deliveryClient.Items.AddRange(clientProfiles.Cast<object>().ToArray()); }
            catch(Exception error){clientProfiles=new List<ClientProfile>();status.Text="客户端设置读取失败："+error.Message;}
            deliveryClient.SelectedIndex=selected==null?0:Math.Max(0,clientProfiles.FindIndex(p=>p.id==selected)+1);
            string previous=(deliveryProject.SelectedItem as DeliveryProject)==null?projectPath:((DeliveryProject)deliveryProject.SelectedItem).Path;
            deliveryProject.SelectedIndex=-1;deliveryProject.Items.Clear();
            foreach(var workflow in workflowStore.Load())deliveryProject.Items.Add(new DeliveryProject {Name=workflow.name,Path=workflowStore.DirectoryFor(workflow)});
            if(!deliveryProject.Items.Cast<DeliveryProject>().Any(p=>string.Equals(p.Path,projectPath,StringComparison.OrdinalIgnoreCase)))deliveryProject.Items.Add(new DeliveryProject {Name=group,Path=projectPath});
            deliveryProject.SelectedIndex=deliveryProject.Items.Cast<DeliveryProject>().ToList().FindIndex(p=>string.Equals(p.Path,previous,StringComparison.OrdinalIgnoreCase));
            if(deliveryProject.SelectedIndex<0 && deliveryProject.Items.Count>0)deliveryProject.SelectedIndex=0;
            deliveryProject.Enabled=deliveryClient.SelectedItem is ClientProfile;
        }
        private static JanusButton Button(string text, EventHandler action)
        {
            JanusButton button = new JanusButton(text); button.Click += action; return button;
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
            try
            {
                using (var editor = new PreviewEditor(preview.Text, preview.SelectionStart))
                    if (editor.ShowDialog(this) == DialogResult.OK)
                    {
                        preview.Text = editor.EditedText;
                        status.Text = "完整提示词已更新，可继续复制或粘贴。";
                    }
            }
            finally { editingPreview = false; }
        }
        internal void ManageLibrary()
        {
            if (delivering) return;
            if (managementView != null) { managementView.Focus(); return; }
            try
            {
                var view = new WorkflowManager(workflowStore, group, current == null ? null : current.SourceId);
                managedWorkflow = view.Document.Workflows.FirstOrDefault(w => w.name == group);
                fillingVisibility = Controls.Cast<Control>().ToDictionary(control => control, control => control.Visible);
                managementView = view;
                foreach (Control control in fillingVisibility.Keys)
                    if (control != back && control != minimize && control != maximize && control != close) control.Hide();
                managementHost = new Panel { BackColor = JanusTheme.Background };
                Controls.Add(managementHost);
                view.ReturnRequested += delegate { ReturnToFilling(); };
                back.Text = "返回填写"; Text = "JANUS · 工作流与提示词管理"; AccessibleName = Text;
                PerformLayout(); view.Embed(managementHost); managementHost.BringToFront(); Invalidate();
            }
            catch (Exception e) { RestoreFillingView(); MessageBox.Show(this, e.Message, "管理工作流与提示词"); }
        }
        internal bool ReturnToFilling(DialogResult? decision = null)
        {
            if (managementView == null) return true;
            if (!managementView.CanLeave(decision)) return false;
            if (managementView.HasSaved)
            {
                try { RefreshLibraryAfterSave(); }
                catch (Exception e) { MessageBox.Show(this, e.Message, "刷新提示词"); return false; }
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
            current = null; templates.Clear(); templates.AddRange(next); drafts.Clear(); previews.Clear();
            group = workflow == null ? "JANUS" : workflow.name; projectPath = workflow == null ? workflowStore.Root : workflowStore.DirectoryFor(workflow);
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
            Filter(search.Text);
            var selected = previousCurrent == null ? null : next.FirstOrDefault(t => previousCurrent.SourceId != null ? t.SourceId == previousCurrent.SourceId : t.Name == previousCurrent.Name);
            if (selected != null)
            {
                if (!list.Items.Contains(selected)) search.Text = "";
                list.SelectedItem = selected;
            }
            if (presetId != null && previousGroup == group && previousCurrent != null && current != null && previousCurrent.SourceId == current.SourceId) ReloadPresets(presetId);
            status.Text = "";
        }
        private void RestoreFillingView()
        {
            if (managementView != null && !managementView.IsDisposed) managementView.Dispose();
            if (managementHost != null) { managementHost.Dispose(); managementHost = null; }
            managementView = null; managedWorkflow = null;
            if (fillingVisibility != null) foreach (var pair in fillingVisibility) if (!pair.Key.IsDisposed) pair.Key.Visible = pair.Value;
            fillingVisibility = null;
            back.Text = "返回工作流"; Text = "JANUS · " + group + " · 工作流提示词"; AccessibleName = Text;
            PerformLayout(); Invalidate(); preview.Focus();
        }
        private void ToggleSettings()
        {
            settings.Visible = !settings.Visible; tuning.Text = (settings.Visible ? "⌃" : "⌄") + "  粘贴与发送设置";
            if (settings.Visible) settings.BringToFront();
        }
        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (!built || disposingComposer || Disposing || IsDisposed || ClientSize.Width < P(400)) return;
            int width = ClientSize.Width, height = ClientSize.Height;
            if (managementHost != null) managementHost.Bounds = new Rectangle(P(1), P(72), width - P(2), height - P(73));
            back.Bounds = new Rectangle(width - P(322), P(20), P(154), P(32));
            minimize.Bounds = new Rectangle(width - P(154), P(16), P(40), P(40));
            maximize.Bounds = new Rectangle(width - P(108), P(16), P(40), P(40));
            close.Bounds = new Rectangle(width - P(62), P(16), P(40), P(40));
            searchFrame.Bounds = new Rectangle(P(24), P(92), P(218), P(38));
            list.Bounds = new Rectangle(P(21), P(144), P(224), Math.Max(P(80), height - P(256)));
            int footerTop = height - P(104), footerY = footerTop + (P(104) - P(36)) / 2;
            manager.Bounds = new Rectangle(P(24), footerY, P(213), P(36));
            int left = P(266), contentWidth = width - left - P(21), bodyHeight = height - P(194);
            bodyHeight-=P(54);
            int targetTop=height-P(158);
            deliveryLabel.Bounds=new Rectangle(left,targetTop,P(70),P(36));
            deliveryClient.Bounds=new Rectangle(deliveryLabel.Right+P(8),targetTop,P(190),P(36));
            clientSettings.Bounds=new Rectangle(width-P(145),targetTop,P(121),P(36));
            deliveryProject.Bounds=new Rectangle(deliveryClient.Right+P(12),targetTop,Math.Max(P(100),clientSettings.Left-deliveryClient.Right-P(24)),P(36));
            int inputHeight = MeasureFields(Math.Max(1, contentWidth - P(44))).Height;
            int desiredTopHeight = P(140) + inputHeight;
            int previewReserve = fieldFrames.All(frame => !frame.Editor.Multiline) && desiredTopHeight <= bodyHeight - P(176) ? P(176) : P(234);
            int topHeight = fieldFrames.Count == 0 ? P(150) : Math.Min(Math.Min((int)(bodyHeight * .68), bodyHeight - previewReserve), Math.Max(P(180), desiredTopHeight));
            taskCard.Bounds = new Rectangle(left, P(80), contentWidth, topHeight);
            presetDelete.Bounds = new Rectangle(taskCard.Width - P(84), P(66), P(62), P(38));
            presetUpdate.Bounds = new Rectangle(presetDelete.Left - P(94), P(66), P(86), P(38));
            presetSave.Bounds = new Rectangle(presetUpdate.Left - P(94), P(66), P(86), P(38));
            presetChoice.Bounds = new Rectangle(P(22), P(66), presetSave.Left - P(30), P(38));
            previewCard.Bounds = new Rectangle(left, taskCard.Bottom + P(12), contentWidth, bodyHeight - topHeight - P(12));
            int fieldsTop = fieldFrames.Count == 0 ? P(68) : P(120);
            fields.Bounds = new Rectangle(P(22), fieldsTop, contentWidth - P(44), Math.Max(P(40), topHeight - fieldsTop - P(20)));
            previewEdit.Bounds = new Rectangle(contentWidth - P(142), P(13), P(120), P(32));
            preview.Bounds = new Rectangle(P(38), P(89), Math.Max(P(50), contentWidth - P(76)), Math.Max(P(30), previewCard.Height - P(125)));
            tuning.Bounds = new Rectangle(left, footerY, P(198), P(36));
            drag.Bounds = new Rectangle(tuning.Right + P(12), footerY, P(137), P(36));
            paste.Bounds = new Rectangle(width - P(176), footerY, P(152), P(36));
            submit.Bounds = new Rectangle(paste.Left - P(156), footerY, P(144), P(36));
            copy.Bounds = new Rectangle(submit.Left - P(85), footerY, P(73), P(36));
            // At smaller widths the drag affordance moves above the settings edge,
            // keeping all three output actions at their normal readable size.
            if (drag.Right + P(15) > copy.Left)
            {
                tuning.Width = P(148); tuning.Text = settings.Visible ? "⌃  粘贴设置" : "⌄  粘贴设置";
                drag.Bounds = new Rectangle(tuning.Right + P(6), footerY, Math.Max(P(90), copy.Left - tuning.Right - P(18)), P(36));
                drag.Text = "↓ 拖入";
            }
            else { tuning.Text = (settings.Visible ? "⌃" : "⌄") + "  粘贴与发送设置"; drag.Text = "↓  拖入 Agent"; }
            status.Bounds = new Rectangle(left, height - P(28), contentWidth, P(18));
            settings.Bounds = new Rectangle(left, footerY - P(118), Math.Min(contentWidth, P(580)), P(104));
            int optionWidth = (settings.Width - P(64)) / 3;
            for (int i = 0; i < 3; i++)
            {
                settings.Controls[i].Bounds = new Rectangle(P(20) + i * (optionWidth + P(12)), P(47), optionWidth, P(34));
                settings.Controls[i + 3].Bounds = new Rectangle(P(20) + i * (optionWidth + P(12)), P(17), optionWidth, P(24));
            }
            LayoutFields();
            if (Width > 0 && Height > 0)
            {
                Region previous = Region;
                using (GraphicsPath path = JanusTheme.Round(new RectangleF(0, 0, Width, Height), WindowState == FormWindowState.Maximized ? 0 : P(12))) Region = new Region(path);
                if (previous != null) previous.Dispose();
            }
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
                return Math.Max(P(20), (int)Math.Ceiling(graphics.MeasureString(label.Text, label.Font, Math.Max(1, width - P(4))).Height) + P(4));
        }
        private FieldLayout MeasureFields(int width)
        {
            var result = new FieldLayout { Width = width };
            if (fieldFrames.Count == 0) return result;
            int columnGap = P(16), labelGap = P(12), rowGap = P(14);
            bool columns = width >= P(700);
            int columnWidth = (width - columnGap) / 2;
            int inlineLimit = Math.Min(P(112), (columns ? columnWidth : width) - P(168) - labelGap);
            var rows = new List<int[]>();
            Func<int, bool> canPair = index => index < fieldFrames.Count && !fieldFrames[index].Editor.Multiline
                && selectors.ContainsKey(fieldFrames[index].Editor.AccessibleName) && LabelWidth(index) <= inlineLimit;
            for (int i = 0; i < fieldFrames.Count;)
            {
                if (columns && canPair(i) && canPair(i + 1)) { rows.Add(new[] { i, i + 1 }); i += 2; }
                else { rows.Add(new[] { i }); i++; }
            }
            // Short labels align within their column. Long labels never widen that
            // column; they use a full-width, wrapping label above their input instead.
            int[] labelWidths = { P(40), P(40) };
            foreach (int[] row in rows)
                for (int side = 0; side < row.Length; side++)
                    if (!fieldFrames[row[side]].Editor.Multiline && LabelWidth(row[side]) <= inlineLimit)
                        labelWidths[side] = Math.Max(labelWidths[side], LabelWidth(row[side]));
            int y = 0;
            foreach (int[] row in rows)
            {
                int rowHeight = 0;
                for (int side = 0; side < row.Length; side++)
                {
                    int index = row[side], left = side == 0 ? 0 : columnWidth + columnGap;
                    int cellWidth = row.Length == 1 ? width : side == 0 ? columnWidth : width - left;
                    bool stacked = fieldFrames[index].Editor.Multiline || LabelWidth(index) > inlineLimit;
                    int inputHeight = P(fieldFrames[index].Editor.Multiline ? 72 : 38);
                    var item = new FieldPlacement { Index = index, Stacked = stacked };
                    if (stacked)
                    {
                        int labelHeight = WrappedLabelHeight(fieldLabels[index], cellWidth);
                        item.Label = new Rectangle(left, y, cellWidth, labelHeight);
                        item.Input = new Rectangle(left, y + labelHeight + P(4), cellWidth, inputHeight);
                    }
                    else
                    {
                        item.Label = new Rectangle(left, y, labelWidths[side], inputHeight);
                        item.Input = new Rectangle(left + labelWidths[side] + labelGap, y, cellWidth - labelWidths[side] - labelGap, inputHeight);
                    }
                    rowHeight = Math.Max(rowHeight, item.Input.Bottom - y); result.Items.Add(item);
                }
                y += rowHeight + rowGap;
            }
            result.Height = y - rowGap;
            return result;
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
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = ClientRectangle;
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (var fill = new SolidBrush(JanusTheme.Background)) g.FillRectangle(fill, rect);
            using (SolidBrush sidebar = new SolidBrush(JanusTheme.Panel)) g.FillRectangle(sidebar, P(1), P(72), P(252), Height - P(73));
            using (Pen line = new Pen(JanusTheme.Divider))
            {
                if (managementView == null) g.DrawLine(line, P(253), P(1), P(253), Height - P(1));
                g.DrawLine(line, P(1), Height - P(104), Width - P(1), Height - P(104));
                g.DrawLine(line, P(1), P(70), Width - P(1), P(70));
                g.DrawLine(line, Width - P(161), P(24), Width - P(161), P(48));
            }
            JanusTheme.Crest(g, crest, new RectangleF(P(24), P(14), P(44), P(44)));
            using (Font brand = new Font("Segoe UI", 18, FontStyle.Regular))
                JanusTheme.Text(g, "J A N U S", brand, JanusTheme.GoldLight, new Rectangle(P(81), P(8), P(155), P(31)), ContentAlignment.MiddleLeft);
            using (Font subtitle = JanusTheme.Font(9))
                JanusTheme.Text(g, managementView == null ? "工作流提示词" : "工作流与提示词管理", subtitle, JanusTheme.Muted, new Rectangle(P(82), P(37), P(160), P(22)), ContentAlignment.MiddleLeft);
            int contextX = P(266), contextWidth = back.Left - contextX - P(22);
            if (contextWidth > P(70) && managementView == null)
            {
                using (Font title = JanusTheme.Font(13, FontStyle.Bold))
                    JanusTheme.Text(g, group, title, JanusTheme.Ink, new Rectangle(contextX, P(16), contextWidth, P(40)), ContentAlignment.MiddleLeft);
            }
            using (GraphicsPath border = JanusTheme.Round(new RectangleF(0, 0, Width - 1f, Height - 1f), P(12)))
            using (Pen pen = new Pen(JanusTheme.WindowBorder)) g.DrawPath(pen, border);
            base.OnPaint(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < P(70)) { ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseDoubleClick(MouseEventArgs e) { if (e.Y < P(70)) ToggleMaximize(); base.OnMouseDoubleClick(e); }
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
            if (managementView != null && !managementView.CanLeave()) e.Cancel = true;
            base.OnFormClosing(e);
        }
        private void Filter(string query)
        {
            SelectTemplate(null); list.Items.Clear();
            foreach (PromptTemplate t in templates.Where(t => t.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 || t.Content.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0)) list.Items.Add(t);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            else
            {
                taskCard.Detail = templates.Count == 0 ? "暂无提示词，请先新增" : "未找到匹配模板";
                if (templates.Count == 0) status.Text = "暂无提示词。点击左下角“管理工作流与提示词”即可新增。";
            }
        }
        private void SelectTemplate(PromptTemplate template)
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
            if (template == null) { rendering = true; preview.Clear(); rendering = false; ReloadPresets(null); presetChoice.Visible = presetSave.Visible = presetUpdate.Visible = presetDelete.Visible = false; taskCard.Title = "请选择模板"; taskCard.Detail = ""; taskCard.Invalidate(); PerformLayout(); return; }
            fields.SuspendLayout();
            updatingChoices = true;
            foreach (string name in Variables.Matches(template.Content).Cast<Match>().Select(m => m.Groups[1].Value.Trim()).Distinct())
            {
                if (name == "clipboard" || name == "date" || name == "time") continue;
                Label label = new JanusFieldLabel { Text = name, Font = JanusTheme.Font(9.5f), ForeColor = JanusTheme.Secondary, TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = false, UseMnemonic = false, UseCompatibleTextRendering = true, BackColor = Color.Transparent, Margin = Padding.Empty, AccessibleName = name };
                TextBox editor = new TextBox { Multiline = Regex.IsMatch(name, "输入|目标|要求|约束|证据|记录|描述|内容|交接|疑问"), AcceptsReturn = true, AccessibleName = name };
                JanusTheme.Cue(editor, "填写" + name);
                if (editor.Multiline) editor.ScrollBars = ScrollBars.Vertical;
                Dictionary<string, string> draft;
                bool hasDraft = drafts.TryGetValue(template, out draft) && draft.ContainsKey(name);
                if (hasDraft) editor.Text = draft[name];
                JanusInput frame = new JanusInput(editor);
                VariableDefinition definition;
                if (template.Variables != null && template.Variables.TryGetValue(name, out definition))
                {
                    if (definition.optional) label.Text = name + "（选填）";
                    if (definition.IsSelect)
                    {
                        editor.Multiline = false; editor.Visible = false;
                        JanusSelect choice = new JanusSelect { Font = editor.Font, AccessibleName = name };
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
            if (values.Count == 0) fieldBody.Controls.Add(new Label { Text = "此模板无需填写变量，可直接预览或投递。", AutoSize = true, ForeColor = JanusTheme.Muted, Location = new Point(0, P(12)) });
            updatingChoices = false; RefreshDependentChoices(null);
            presetChoice.Visible = presetSave.Visible = presetUpdate.Visible = presetDelete.Visible = values.Count > 0;
            fields.ResumeLayout(); PerformLayout(); LayoutFields(); Render();
            string saved;
            Dictionary<string, string> savedInputs;
            bool inputsUnchanged = !drafts.TryGetValue(template, out savedInputs) || savedInputs.All(pair => values.ContainsKey(pair.Key) && values[pair.Key].Text == pair.Value);
            if (inputsUnchanged && previews.TryGetValue(template, out saved)) { rendering = true; preview.Text = saved; rendering = false; }
            ReloadPresets(null);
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
            if (MessageBox.Show(this, "删除预设“" + preset.name + "”？当前填写内容会保留。", "删除填写预设", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try { DeleteFillingPreset(preset.id); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException)) throw; status.Text = e.Message; }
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
            var required = values.Where(pair => current.Variables == null || !current.Variables.ContainsKey(pair.Key) || !current.Variables[pair.Key].optional).ToArray();
            taskCard.Title = "填写变量" + (required.Length == 0 ? "" : " · " + required.Count(v => !string.IsNullOrWhiteSpace(v.Value.Text)) + "/" + required.Length);
            taskCard.Detail = "";
            taskCard.Invalidate();
        }
        private bool HasText()
        {
            if (delivering) return false;
            var entered = values.ToDictionary(pair => pair.Key, pair => pair.Value.Text);
            if (current != null && current.Variables != null)
                foreach (var pair in current.Variables.Where(p => p.Value.IsSelect))
                {
                    TextBox input;
                    if (values.TryGetValue(pair.Key, out input) && pair.Value.optional && string.IsNullOrWhiteSpace(input.Text)) continue;
                    if (input == null || !pair.Value.AllowedOptions(entered).Contains(input.Text)) { status.Text = "请选择“" + pair.Key + "”的值。"; return false; }
                }
            if (consumed) { status.Text = "本次投递可能已执行，请检查输入框；重新选择模板后再发起新投递。"; return false; }
            if (!string.IsNullOrWhiteSpace(preview.Text)) return true;
            status.Text = "请先选择模板并填写内容。"; return false;
        }
        private async Task Deliver(bool send)
        {
            if (!HasText()) return;
            delivering = true;
            string text = preview.Text, pasteCombo = pasteKey.Text, sendCombo = sendKey.Text;
            int wait = (int)delay.Value;
            var profile=deliveryClient.SelectedItem as ClientProfile;
            var project=deliveryProject.SelectedItem as DeliveryProject;
            ClientDeliveryTrace deliveryTrace=null;
            if(profile!=null) {
                try { ClientDelivery.ValidateProject(project==null?null:project.Path); }
                catch(Exception error){delivering=false;status.Text=error.Message;return;}
            }
            Hide();
            try {
                if(profile!=null) {
                    deliveryTrace=new ClientDeliveryTrace(profile.id);
                    await ClientDelivery.Deliver(this,profile,project.Path,text,pasteCombo,send,sendCombo,wait,project.Name,deliveryTrace.Record);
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
                    MessageBox.Show(this, e.Message, consumed ? "请先检查目标输入框" : "自动粘贴未完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            finally { delivering = false; }
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing && !disposingComposer) {
                disposingComposer=true;
                try {base.Dispose(true);}finally{tips.Dispose();crest.Dispose();}
            } else base.Dispose(disposing);
        }
    }

    internal sealed class PreviewEditor : Form
    {
        private readonly TextBox editor;
        internal string EditedText { get { return editor.Text; } }
        internal PreviewEditor(string text, int selectionStart = 0, string title = "JANUS · 编辑完整提示词", string hint = "编辑完整正文，完成后回填预览。Ctrl+Enter 完成 · Esc 取消")
        {
            Text = title; AccessibleName = Text;
            JanusTheme.DarkWindow(this);
            BackColor = JanusTheme.Background; ForeColor = JanusTheme.Ink; Font = JanusTheme.Font(10);
            StartPosition = FormStartPosition.CenterParent; TopMost = false; KeyPreview = true;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Size = new Size(Math.Min(JanusTheme.P(1160), area.Width - 40), Math.Min(JanusTheme.P(900), area.Height - 50));
            MinimumSize = new Size(JanusTheme.P(640), JanusTheme.P(440));
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(JanusTheme.P(20)), ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, JanusTheme.P(34)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, JanusTheme.P(58)));
            Controls.Add(layout);
            layout.Controls.Add(new Label { Text = hint, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
            editor = new TextBox { Text = text, Multiline = true, AcceptsReturn = true, AcceptsTab = true, ScrollBars = ScrollBars.Vertical,
                Dock = DockStyle.None, Font = JanusTheme.Font(11), BackColor = JanusTheme.Input, ForeColor = JanusTheme.Ink,
                BorderStyle = BorderStyle.FixedSingle, AccessibleName = "完整提示词编辑区", MaxLength = 0 };
            var editingFrame = new JanusInput(editor) { Dock = DockStyle.Fill, Expandable = false, EditorPadding = new Padding(JanusTheme.P(16), JanusTheme.P(14), JanusTheme.P(16), JanusTheme.P(14)) };
            editor.Font = JanusTheme.Font(11); layout.Controls.Add(editingFrame);
            JanusScrollbars.Attach(editor);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, JanusTheme.P(12), 0, 0) };
            var apply = new JanusButton("完成编辑") { Primary = true, DialogResult = DialogResult.OK, Size = new Size(JanusTheme.P(130), JanusTheme.P(40)) };
            var cancel = new JanusButton("取消") { DialogResult = DialogResult.Cancel, Size = apply.Size };
            apply.Margin = cancel.Margin = new Padding(JanusTheme.P(12), 0, 0, 0);
            footer.Controls.Add(apply); footer.Controls.Add(cancel); layout.Controls.Add(footer);
            CancelButton = cancel;
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.Control && e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; DialogResult = DialogResult.OK; Close(); } };
            Shown += delegate { editor.Focus(); editor.SelectionStart = Math.Max(0, Math.Min(selectionStart, editor.TextLength)); editor.ScrollToCaret(); };
        }
        internal void ConfigureInput(bool wordWrap, int maxLength)
        {
            editor.WordWrap = wordWrap; editor.ScrollBars = wordWrap ? ScrollBars.Vertical : ScrollBars.Both;
            editor.MaxLength = maxLength;
        }
    }
}
