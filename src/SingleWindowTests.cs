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
    internal static class SingleWindowTests
    {
        private static int checks;
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target); }
        private static void Call(object target, string method) { target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null); }
        private static IEnumerable<Control> Descendants(Control parent)
        { foreach (Control child in parent.Controls) { yield return child; foreach (var next in Descendants(child)) yield return next; } }
        private static FlowButton Button(Control parent, string text) { return Descendants(parent).OfType<FlowButton>().Single(b => b.Text == text); }
        private static int Windows() { return Application.OpenForms.Cast<Form>().Count(f => f.TopLevel && f.Visible); }
        private static void Inline(PromptComposer root, IntPtr handle, int windows, Type type)
        {
            var page = root.ActiveInlinePage;
            Check(page != null && page.GetType() == type, "Expected inline page: " + type.Name);
            Check(!page.TopLevel && page.TopLevelControl == root && root.Handle == handle && Windows() == windows, "Editing keeps the original top-level window");
            Check(page.Parent.ClientRectangle.Contains(page.Bounds), "Inline page remains inside its content region");
        }
        private static void Run(string root)
        {
            var definition = new PromptWorkflows.WorkflowDefinition { name = "WRITING", directory = "", templates = new[] {
                new PromptWorkflows.WorkflowTemplate { id="main",name="示例",content="语言：{{语言}}\n要求：{{改写要求}}\n原文：{{原文}}",variables=new Dictionary<string,VariableDefinition> {
                    {"语言",new VariableDefinition{type="select",options=new[]{"中文","English"},@default="中文"}},
                    {"改写要求",new VariableDefinition{type="text",@default="保留原意"}},
                    {"原文",new VariableDefinition{type="text",@default="待处理内容"}}
                }}
            }};
            string bundle=Path.Combine(root,"defaults.json");File.WriteAllText(bundle,new JavaScriptSerializer().Serialize(new[]{definition}));
            var store=new WorkflowStore(Path.Combine(root,"workflows.json"),bundle,root);
            using(var form=new PromptComposer("WRITING",store.Templates(store.Load()),root,new FillingPresetStore(Path.Combine(root,"presets.json")),store))
            {
                form.Opacity=0;form.Show();Application.DoEvents();IntPtr handle=form.Handle;int windows=Windows();
                foreach(var size in new[]{form.MinimumSize,new Size(FlowTheme.P(1280),FlowTheme.P(820))}) {
                    form.Size=size;form.PerformLayout();
                    Check(!form.Controls.OfType<FlowButton>().Any(b=>b.Visible && (b.Text=="+" || b.Text=="返回工作流")),"Removed navigation actions do not appear");
                    var frames=Field<List<FlowInput>>(form,"fieldFrames");var labels=Field<List<Label>>(form,"fieldLabels");
                    for(int i=0;i<frames.Count;i++)Check(labels[i].Left==frames[i].Left && labels[i].Width==frames[i].Width && frames[i].Top-labels[i].Bottom==FlowTheme.P(6),"All parameters share the same label-above-input layout");
                    Call(form,"ToggleSettings");var settings=Field<FlowCard>(form,"settings");
                    Check(settings.Visible && settings.Right<=FlowTheme.P(224) && settings.Bottom<Field<FlowButton>(form,"tuning").Top,"Settings open above their button inside the sidebar");
                    Check(settings.Controls.Cast<Control>().All(c=>settings.ClientRectangle.Contains(c.Bounds)),"Settings controls fit inside the sidebar panel");
                    Call(form,"ToggleSettings");
                }
                var inputs=Field<Dictionary<string,TextBox>>(form,"values");var preview=Field<TextBox>(form,"preview");
                Check(inputs["原文"].Multiline && inputs["改写要求"].Multiline,"Long text parameters use matching expandable inputs");
                var project=Field<FlowSelect>(form,"deliveryProject");
                Check(!project.Enabled && project.WhiteWhenDisabled && Field<Label>(form,"deliveryLabel").BackColor==Color.White,"Both target fields keep white surfaces in manual mode");

                Call(form,"EditPreview");Inline(form,handle,windows,typeof(PreviewEditor));
                Field<TextBox>(form.ActiveInlinePage,"editor").Text="手工预览，保留草稿";
                Button(form.ActiveInlinePage,"完成编辑").PerformClick();
                Check(form.ActiveInlinePage==null && preview.Text=="手工预览，保留草稿","Completing inline preview editing updates the existing preview");
                Call(form,"EditPreview");Field<TextBox>(form.ActiveInlinePage,"editor").Text="应取消";Button(form.ActiveInlinePage,"取消").PerformClick();
                Check(preview.Text=="手工预览，保留草稿","Canceling inline preview leaves the previous text intact");

                Call(inputs["原文"].Parent,"ExpandEditor");Inline(form,handle,windows,typeof(PreviewEditor));
                Field<TextBox>(form.ActiveInlinePage,"editor").Text="原文第一行\r\n原文第二行";Button(form.ActiveInlinePage,"完成编辑").PerformClick();
                Check(inputs["原文"].Text.Contains("第二行") && preview.Text.Contains("第二行"),"Parameter completion updates its original field and preview");
                Call(inputs["原文"].Parent,"ExpandEditor");Field<TextBox>(form.ActiveInlinePage,"editor").Text="应取消";Button(form.ActiveInlinePage,"取消").PerformClick();
                Check(inputs["原文"].Text.Contains("第二行"),"Canceling parameter expansion preserves its draft");

                string clientPath=ClientProfileStore.Default.FilePath;
                string before=File.Exists(clientPath)?File.ReadAllText(clientPath):null;
                Field<FlowButton>(form,"clientSettings").PerformClick();Inline(form,handle,windows,typeof(ClientSettingsDialog));
                var clientPage=form.ActiveInlinePage;
                Field<Dictionary<string,TextBox>>(clientPage,"fields")["afterProjectSelect"].Text="invalid";
                Button(clientPage,"保存").PerformClick();
                Check(form.ActiveInlinePage==clientPage && Windows()==windows,"Invalid client settings stay in the same page");
                Button(clientPage,"取消").PerformClick();
                Check((File.Exists(clientPath)?File.ReadAllText(clientPath):null)==before,"Canceling client settings leaves saved profiles untouched");

                var firstWindow=new ClientWindow {Handle=new IntPtr(101),Pid=1,Title="First fixture"};
                var secondWindow=new ClientWindow {Handle=new IntPtr(102),Pid=2,Title="Second fixture"};
                var choose=typeof(ClientWindows).GetMethod("ChooseForDelivery",BindingFlags.Static|BindingFlags.NonPublic);
                var chosen=(System.Threading.Tasks.Task<ClientWindow>)choose.Invoke(null,new object[]{form,new List<ClientWindow>{firstWindow,secondWindow}});
                Inline(form,handle,windows,typeof(Form));
                form.ActiveInlinePage.Controls.OfType<FlowSelect>().Single().SelectedIndex=1;
                Button(form.ActiveInlinePage,"使用此窗口").PerformClick();
                for(int tick=0;tick<100 && !chosen.IsCompleted;tick++){Application.DoEvents();System.Threading.Thread.Sleep(10);}
                Check(chosen.IsCompleted && object.ReferenceEquals(chosen.Result,secondWindow),"Async window choice preserves the selected target after its inline page closes");
                var rejected=(System.Threading.Tasks.Task<ClientWindow>)choose.Invoke(null,new object[]{form,new List<ClientWindow>{firstWindow,secondWindow}});
                Button(form.ActiveInlinePage,"取消").PerformClick();
                for(int tick=0;tick<100 && !rejected.IsCompleted;tick++){Application.DoEvents();System.Threading.Thread.Sleep(10);}
                Check(rejected.IsFaulted && rejected.Exception.GetBaseException().Message.Contains("已取消"),"Canceling window selection stops routing without a target");

                var confirmation=new ProjectHandoff("fixture",root,false,"WRITING");
                var accepted=InlinePages.ShowAsync(form,confirmation);
                Inline(form,handle,windows,typeof(ProjectHandoff));
                Button(form.ActiveInlinePage,"项目已选好，仅粘贴").PerformClick();
                Check(accepted.IsCompleted && accepted.Result==DialogResult.OK && form.Visible,"Project acknowledgement remains explicit in the existing window");
                form.Hide();
                var cancelled=InlinePages.ShowAsync(form,new ProjectHandoff("fixture",root,true,"WRITING"));
                Check(form.Visible && form.ActiveInlinePage!=null,"A hidden delivery owner is temporarily shown for acknowledgement");
                Button(form.ActiveInlinePage,"取消").PerformClick();
                Check(cancelled.IsCompleted && cancelled.Result==DialogResult.Cancel && !form.Visible,"Canceling acknowledgement restores the delivery owner's previous visibility");
                form.Show();

                form.ManageLibrary();var manager=Field<WorkflowManager>(form,"managementView");
                Check(Field<FlowCard>(manager,"workflowCard").Sidebar && new[]{"templateCard","editorCard"}.Select(n=>Field<FlowCard>(manager,n)).All(c=>!c.CountBadge && c.HeaderDivider),"Management uses a sidebar and restores content-card separators without counts");
                Field<FlowButton>(manager,"variableSettings").PerformClick();Inline(form,handle,windows,typeof(VariableEditor));
                var variables=form.ActiveInlinePage;
                var options=Descendants(variables).OfType<TextBox>().Single(t=>t.AccessibleName=="可选值");
                string originalOptions=options.Text;
                Call(options.Parent,"ExpandEditor");Inline(form,handle,windows,typeof(PreviewEditor));
                Field<TextBox>(form.ActiveInlinePage,"editor").Text="中文\r\n日本語";Button(form.ActiveInlinePage,"完成编辑").PerformClick();
                Check(form.ActiveInlinePage==variables && options.Text.Contains("日本語"),"Nested completion returns to variable settings with its text");
                Button(variables,"取消").PerformClick();
                Check(form.ActiveInlinePage==null && !manager.HasUnsavedChanges && SharedVariables.Resolve(manager.Document.Workflows[0].templates[0].content,manager.Document.Workflows[0].templates[0].variables,manager.Document.SharedVariables)["语言"].options.Contains("English"),"Canceling variable settings discards nested draft changes");

                Field<FlowButton>(manager,"variableSettings").PerformClick();variables=form.ActiveInlinePage;
                options=Descendants(variables).OfType<TextBox>().Single(t=>t.AccessibleName=="可选值");options.Text="中文\r\n日本語";
                Button(variables,"保存变量设置").PerformClick();
                Check(form.ActiveInlinePage==null && manager.HasUnsavedChanges,"Variable settings apply to the unsaved management document");
                Check(!form.ReturnToFilling() && form.ActiveInlinePage!=null && Windows()==windows,"Unsaved changes are confirmed in the existing window");
                Button(form.ActiveInlinePage,"取消").PerformClick();
                Check(Field<WorkflowManager>(form,"managementView")==manager && manager.HasUnsavedChanges,"Canceling leave preserves management edits");
                Check(form.ReturnToFilling(DialogResult.Yes) && store.Templates(store.Load())[0].Variables["语言"].options.Contains("日本語"),"Saving management publishes variable changes and returns");

                form.ManageLibrary();manager=Field<WorkflowManager>(form,"managementView");
                Field<FlowButton>(manager,"browse").PerformClick();Inline(form,handle,windows,typeof(InlineDirectoryPicker));
                Button(form.ActiveInlinePage,"选择此目录").PerformClick();
                Check(form.ActiveInlinePage==null && Directory.Exists(Field<TextBox>(manager,"directory").Text),"Directory selection also stays in the current window");
                Check(form.ReturnToFilling(DialogResult.No) && Windows()==windows,"Discarding directory edits returns without an extra window");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            try {SetProcessDPIAware();Application.EnableVisualStyles();Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                string root=Path.Combine(args[0],"single-window-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);Run(root);
                Console.WriteLine("PASS: "+checks+" single-window navigation, nested editing, cancel/save, sidebar settings and directory checks; isolated fixtures only.");return 0;}
            catch(Exception error){Console.Error.WriteLine(error);return 1;}
        }
    }
}
