using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class InlinePages
    {
        internal static PromptComposer Root(Control origin)
        {
            for (Control node = origin; node != null; node = node.Parent)
                if (node is PromptComposer) return (PromptComposer)node;
            return null;
        }

        internal static void Show(Control origin, Form page, Action<DialogResult> completed = null)
        {
            var root = Root(origin);
            if (root != null) { root.OpenInlinePage(page, completed); return; }
            // Standalone component hosts and test fixtures keep their normal lifetime.
            using (page)
            {
                var result = page.ShowDialog(origin == null ? null : origin.FindForm());
                if (completed != null) completed(result);
            }
        }

        internal static Task<DialogResult> ShowAsync(Control origin, Form page)
        {
            var root=Root(origin);
            if(root==null){using(page)return Task.FromResult(page.ShowDialog(origin==null?null:origin.FindForm()));}
            var completion=new TaskCompletionSource<DialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            bool wasVisible=root.Visible;
            FormClosedEventHandler closed=null;
            closed=(sender,args)=>completion.TrySetResult(DialogResult.Cancel);
            root.FormClosed+=closed;
            try {
                if(!wasVisible){root.Show();root.Activate();}
                root.OpenInlinePage(page,result=>{
                    root.FormClosed-=closed;
                    if(!wasVisible && !root.IsDisposed)root.Hide();
                    completion.TrySetResult(result);
                });
            }catch(Exception error){root.FormClosed-=closed;page.Dispose();completion.TrySetException(error);}
            return completion.Task;
        }

        internal static void Message(Control origin, string title, string message)
        { Show(origin, new InlineNotice(title, message, new[] { "返回" }, new[] { DialogResult.OK })); }

        internal static void Confirm(Control origin, string title, string message, Action<DialogResult> completed, bool saveChoice = false)
        {
            Show(origin, new InlineNotice(title, message,
                saveChoice ? new[] { "保存后返回", "放弃修改", "取消" } : new[] { "确认", "取消" },
                saveChoice ? new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel } : new[] { DialogResult.Yes, DialogResult.Cancel }), completed);
        }

        private sealed class InlineNotice : Form
        {
            internal InlineNotice(string title, string message, string[] labels, DialogResult[] results)
            {
                Text = title; BackColor = FlowTheme.Background; Font = FlowTheme.Font(10);
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(FlowTheme.P(24)), ColumnCount = 1, RowCount = 2 };
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(68)));
                layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = message, ForeColor = FlowTheme.Ink, TextAlign = ContentAlignment.MiddleLeft });
                var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, FlowTheme.P(14), 0, 0) };
                for (int i = labels.Length - 1; i >= 0; i--)
                {
                    var button = new FlowButton(labels[i]) { Size = new Size(FlowTheme.P(136), FlowTheme.P(38)), Primary = i == 0, DialogResult = results[i] };
                    footer.Controls.Add(button);
                }
                layout.Controls.Add(footer); Controls.Add(layout);
            }
        }
    }

    internal sealed partial class PromptComposer
    {
        private sealed class InlineState
        {
            internal Form Page;
            internal Action<DialogResult> Completed;
        }
        private readonly List<InlineState> inlinePages = new List<InlineState>();
        private Panel inlineHost;
        private Dictionary<Control, bool> inlineVisibility, inlineEnabled;
        private bool leavePromptOpen, allowClosing;
        internal Form ActiveInlinePage { get { return inlinePages.Count == 0 ? null : inlinePages[inlinePages.Count - 1].Page; } }
        private bool IsCaption(Control control) { return control == minimize || control == maximize || control == close; }
        private bool IsSidebar(Control control) { return control == searchFrame || control == workflows || control == manager || control == tuning; }

        internal void OpenInlinePage(Form page, Action<DialogResult> completed)
        {
            using (FlowTheme.BatchLayout(this))
            {
                if (disposingComposer || IsDisposed) { page.Dispose(); return; }
                if (inlineHost == null)
                {
                    inlineHost = new FlowPageHost { BackColor = FlowTheme.Background, Visible = false };
                    Controls.Add(inlineHost);
                }
                if (inlinePages.Count == 0)
                {
                    if (page is DeliveryNotice)
                    {
                        // Freeze only this form while the acknowledgement is active.
                        var background = new Bitmap(ClientSize.Width, ClientSize.Height);
                        try {
                            DrawToBitmap(background, ClientRectangle);
                            using (var g = Graphics.FromImage(background))
                            using (var shade = new SolidBrush(Color.FromArgb(86, 19, 40, 54)))
                                g.FillRectangle(shade, ClientRectangle);
                            inlineHost.BackgroundImageLayout = ImageLayout.Stretch;
                            inlineHost.BackgroundImage = background.Clone(new Rectangle(1,P(32),ClientSize.Width-2,ClientSize.Height-P(32)-1),background.PixelFormat);
                            background.Dispose();
                        } catch (ArgumentException) { background.Dispose(); }
                    }
                    inlineVisibility = Controls.Cast<Control>().Where(c => c != inlineHost).ToDictionary(c => c, c => c.Visible);
                    inlineEnabled = Controls.Cast<Control>().Where(c => c != inlineHost).ToDictionary(c => c, c => c.Enabled);
                    foreach (Control control in inlineVisibility.Keys)
                    {
                        if (IsCaption(control)) continue;
                        if (control == managementHost && managementView != null) { control.Enabled = false; continue; }
                        if (IsSidebar(control) && managementView == null) control.Enabled = false;
                        else control.Hide();
                    }
                }
                else ActiveInlinePage.Hide();
                page.MinimumSize = Size.Empty; page.TopLevel = false; page.FormBorderStyle = FormBorderStyle.None;
                page.ShowInTaskbar = false; page.AutoScaleMode = AutoScaleMode.None;
                inlinePages.Add(new InlineState { Page = page, Completed = completed });
                inlineHost.Controls.Add(page);
                page.Dock = page is DeliveryNotice ? DockStyle.None : DockStyle.Fill;
                if (page is DeliveryNotice) LayoutInlinePage();
                page.FormClosed += delegate { FinishInlinePage(page); };
                WireInlineButtons(page, page);
                inlineHost.Show(); inlineHost.BringToFront();
                PerformLayout(); page.Show(); page.BringToFront(); page.Select(); Invalidate();
            }
        }

        private static void WireInlineButtons(Control container, Form page)
        {
            foreach (Control control in container.Controls)
            {
                var button = control as Button;
                if (button != null && button.DialogResult != DialogResult.None)
                    button.Click += delegate { if (!page.IsDisposed) { page.DialogResult = button.DialogResult; page.Close(); } };
                WireInlineButtons(control, page);
            }
        }

        internal void CloseInlinePage(DialogResult result)
        {
            var page = ActiveInlinePage;
            if (page != null) { page.DialogResult = result; page.Close(); }
        }

        private void FinishInlinePage(Form page)
        {
            using (FlowTheme.BatchLayout(this))
            {
                if (disposingComposer || IsDisposed || page != ActiveInlinePage) return;
                var state = inlinePages[inlinePages.Count - 1];
                inlinePages.RemoveAt(inlinePages.Count - 1);
                inlineHost.Controls.Remove(page);
                var result = page.DialogResult;
                if (inlinePages.Count > 0) { ActiveInlinePage.Show(); ActiveInlinePage.BringToFront(); }
                else
                {
                    inlineHost.Hide();
                    var snapshot = inlineHost.BackgroundImage;
                    inlineHost.BackgroundImage = null;
                    if (snapshot != null) snapshot.Dispose();
                    foreach (var entry in inlineVisibility) if (!entry.Key.IsDisposed) entry.Key.Visible = entry.Value;
                    foreach (var entry in inlineEnabled) if (!entry.Key.IsDisposed) entry.Key.Enabled = entry.Value;
                    inlineVisibility = inlineEnabled = null;
                    if (managementView == null) RefreshOutputState();
                }
                PerformLayout(); Invalidate();
                if (state.Completed != null) state.Completed(result);
                page.Dispose();
            }
        }

        private void LayoutInlinePage()
        {
            if (inlineHost == null || inlinePages.Count == 0) return;
            var notice = ActiveInlinePage as DeliveryNotice;
            if (notice != null) {
                inlineHost.Bounds = new Rectangle(1, P(32), ClientSize.Width-2, ClientSize.Height-P(32)-1);
                var size = notice.CardSize;
                notice.Bounds = new Rectangle((inlineHost.Width-size.Width)/2,(inlineHost.Height-size.Height)/2,size.Width,size.Height);
                if (notice.Region == null) {
                    using (var shape = FlowTheme.Round(new RectangleF(0,0,size.Width,size.Height),P(12)))
                        notice.Region = new Region(shape);
                }
            } else inlineHost.Bounds = new Rectangle(P(244), P(116), ClientSize.Width - P(266), ClientSize.Height - P(132));
            inlineHost.BringToFront();
        }

        private void AskBeforeLeaving(Action<DialogResult> completed)
        {
            if (leavePromptOpen) return;
            leavePromptOpen = true;
            InlinePages.Confirm(this, "未保存的修改", "当前工作流有未保存的修改，请选择保存、放弃或继续编辑。", result => { leavePromptOpen = false; completed(result); }, true);
        }
    }

    internal sealed class InlineDirectoryPicker : Form
    {
        private readonly TextBox path = new TextBox();
        private readonly FlowSelect drives = new FlowSelect();
        private readonly ListBox folders = new FlowTemplateList();
        private readonly Label status = new Label { ForeColor = FlowTheme.Danger, Dock = DockStyle.Fill };
        private string current;
        private bool loading;
        internal string SelectedPath { get; private set; }

        private sealed class Folder
        {
            internal string Path;
            public override string ToString() { return System.IO.Path.GetFileName(Path); }
        }

        internal InlineDirectoryPicker(string initial, string fallback, bool choose = true)
        {
            Text = choose ? "选择工作目录" : "保存位置"; BackColor = FlowTheme.Background; Font = FlowTheme.Font(10);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(FlowTheme.P(20)), ColumnCount = 3, RowCount = 4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, FlowTheme.P(90)));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, FlowTheme.P(94)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(46)));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(30)));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, FlowTheme.P(56)));
            drives.Dock = DockStyle.Fill; drives.AccessibleName = "磁盘";
            drives.Items.AddRange(DriveInfo.GetDrives().Select(d => (object)d.Name).ToArray());
            layout.Controls.Add(drives, 0, 0);
            layout.Controls.Add(new FlowInput(path) { Dock = DockStyle.Fill }, 1, 0);
            var up = new FlowButton("上一级") { Dock = DockStyle.Fill };
            up.Click += delegate { var parent = Directory.GetParent(current); if (parent != null) LoadDirectory(parent.FullName); };
            layout.Controls.Add(up, 2, 0);
            folders.Dock = DockStyle.Fill; folders.AccessibleName = "文件夹";
            folders.DoubleClick += delegate { var folder = folders.SelectedItem as Folder; if (folder != null) LoadDirectory(folder.Path); };
            layout.Controls.Add(folders, 0, 1); layout.SetColumnSpan(folders, 3);
            layout.Controls.Add(status, 0, 2); layout.SetColumnSpan(status, 3);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var accept = new FlowButton(choose ? "选择此目录" : "返回") { Primary = true, Size = new Size(FlowTheme.P(150), FlowTheme.P(38)) };
            accept.Click += delegate { var folder = folders.SelectedItem as Folder; SelectedPath = folder == null ? current : folder.Path; DialogResult = DialogResult.OK; Close(); };
            footer.Controls.Add(accept);
            if (choose) footer.Controls.Add(new FlowButton("取消") { DialogResult = DialogResult.Cancel, Size = accept.Size });
            layout.Controls.Add(footer, 0, 3); layout.SetColumnSpan(footer, 3); Controls.Add(layout);
            drives.SelectedIndexChanged += delegate { if (!loading) LoadDirectory(drives.Text); };
            path.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { LoadDirectory(path.Text); e.SuppressKeyPress = true; } };
            LoadDirectory(Directory.Exists(initial) ? initial : Directory.Exists(fallback) ? fallback : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        }

        private void LoadDirectory(string requested)
        {
            try
            {
                string next = System.IO.Path.GetFullPath(requested);
                var children = Directory.GetDirectories(next).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToArray();
                loading = true; current = next; path.Text = next; drives.Text = System.IO.Path.GetPathRoot(next);
                folders.Items.Clear(); folders.Items.AddRange(children.Select(p => (object)new Folder { Path = p }).ToArray());
                status.Text = "";
            }
            catch (Exception error) { status.Text = error.Message; }
            finally { loading = false; }
        }
    }
}
