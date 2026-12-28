using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FlowLaunch
{
    // FlowLaunch reads the existing library without migrating or writing PromptDock data.
    internal sealed class PromptTemplate
    {
        internal string Name, Content, ProjectPath, SourceId;
        internal string[] Tags;
        internal Dictionary<string, VariableDefinition> Variables;
    }

    internal static class PromptWorkflows
    {
        private static Form active;
        internal static List<PromptTemplate> ProjectTemplates()
        {
            WorkflowStore store = WorkflowStore.Default;
            return store.Templates(store.Load());
        }
        internal sealed class WorkflowDefinition
        {
            internal Dictionary<string, VariableDefinition> SharedDefinitions;
            public string name { get; set; }
            public string directory { get; set; }
            public bool? include_promptdock { get; set; }
            public WorkflowTemplate[] templates { get; set; }
            public override string ToString() { return name ?? ""; }
        }
        internal sealed class WorkflowTemplate
        {
            public string id { get; set; }
            public string name { get; set; }
            public string content { get; set; }
            public Dictionary<string, VariableDefinition> variables { get; set; }
            public override string ToString() { return name ?? ""; }
        }
        internal static bool OpenManager(IWin32Window owner = null, string group = null, string templateId = null, Action openPortal = null)
        {
            var existing = owner as PromptComposer ?? active as PromptComposer;
            if (existing != null && !existing.IsDisposed)
            {
                if (existing.WindowState == FormWindowState.Minimized) existing.WindowState = FormWindowState.Normal;
                existing.Show(); existing.BringToFront(); existing.Activate(); existing.ManageLibrary(); return false;
            }
            try
            {
                var store = WorkflowStore.Default; var definitions = store.Load();
                var workflow = definitions.FirstOrDefault(w => string.Equals(w.name, group, StringComparison.OrdinalIgnoreCase)) ?? definitions.FirstOrDefault();
                var items = workflow == null ? new List<PromptTemplate>() : store.Templates(definitions).Where(t => t.Tags.Contains(workflow.name)).ToList();
                if (active != null && !active.IsDisposed) active.Close();
                var composer = new PromptComposer(workflow == null ? "FlowLaunch" : workflow.name, items, workflow == null ? store.Root : store.DirectoryFor(workflow), FillingPresetStore.Default, store);
                AttachComposer(composer, owner as Form, openPortal);
                composer.Show(); composer.ManageLibrary(); return false;
            }
            catch (Exception e) { MessageBox.Show(e.Message, "管理工作流与提示词"); return false; }
        }
        private static void AttachComposer(PromptComposer composer, Form sphere, Action openPortal)
        {
            active = composer;
            composer.BackRequested += delegate
            {
                composer.Close(); if (!composer.IsDisposed) return;
                if (active == composer) active = null;
                if (sphere != null && !sphere.IsDisposed) Show(sphere, openPortal);
            };
            composer.FormClosed += delegate { if (active == composer) active = null; };
        }
        internal static void Show(Form sphere, Action openPortal = null)
        {
            if (active != null && !active.IsDisposed) { if (active.WindowState == FormWindowState.Minimized) active.WindowState = FormWindowState.Normal; active.Show(); active.Activate(); return; }
            try
            {
                WorkflowStore store = WorkflowStore.Default;
                var definitions = store.Load();
                if (definitions.Count == 0)
                {
                    OpenManager(sphere, null, null, openPortal);
                    return;
                }
                List<PromptTemplate> templates = store.Templates(definitions);
                WorkflowWheel wheel = new WorkflowWheel(definitions.Select(d => d.name), sphere);
                active = wheel;
                wheel.OpenRequested += delegate { active = null; if (openPortal != null) openPortal(); };
                wheel.FormClosed += delegate { if (active == wheel) active = null; };
                wheel.Selected += delegate(string group)
                {
                    wheel.Close();
                    var definition = definitions.First(d => d.name == group);
                    PromptComposer composer = new PromptComposer(group, templates.Where(t => t.Tags.Contains(group)).ToList(), store.DirectoryFor(definition));
                    AttachComposer(composer, sphere, openPortal);
                    composer.Show();
                };
                wheel.Show();
            }
            catch (Exception e) { MessageBox.Show(e.Message, "提示词工作流"); }
        }
    }

    internal sealed class PickHint : Form
    {
        internal PickHint(bool send)
        {
            Text = "选择目标输入框"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Bounds = new Rectangle(area.Left + (area.Width - FlowTheme.P(620)) / 2, area.Top + FlowTheme.P(12), FlowTheme.P(620), FlowTheme.P(48));
            BackColor = FlowTheme.Hover; ForeColor = FlowTheme.Ink;
            Controls.Add(new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Microsoft YaHei UI", 11), Text = "点击 Agent 输入框 → " + (send ? "粘贴并发送" : "仅粘贴") + "    ·    Esc 取消 / 20 秒超时" });
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x20 | 0x80; return cp; }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }
            base.WndProc(ref m);
        }
    }
}
