using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
namespace FlowLaunch {
 internal static class FlowLaunchTests {
  private static int checks;
  private static void Check(bool ok,string text){if(!ok)throw new Exception(text);checks++;}
  private static T Field<T>(object o,string name){return (T)o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(o);}
  private static string Hash(string path){using(var h=SHA256.Create())return Convert.ToBase64String(h.ComputeHash(File.ReadAllBytes(path)));}
  private static PromptWorkflows.WorkflowDefinition Definition(string name){return new PromptWorkflows.WorkflowDefinition{name=name,directory="",templates=new[]{new PromptWorkflows.WorkflowTemplate{id="start-"+name,name="启动研究",content="任务：{{任务}}",variables=new Dictionary<string,VariableDefinition>{{"任务",new VariableDefinition{type="text",@default=name}}}},new PromptWorkflows.WorkflowTemplate{id="resume-"+name,name="续接研究",content="续接 {{研究ID}}"}}};}
  private static void Migration(string root){
   string legacy=Path.Combine(root,"legacy"),target=Path.Combine(root,"new-profile");Directory.CreateDirectory(legacy);
   foreach(string name in new[]{"workflows.json","filling-presets.json","clientProfiles.json","position.txt"})File.WriteAllText(Path.Combine(legacy,name),"fixture-"+name);
   var hashes=Directory.GetFiles(legacy).ToDictionary(Path.GetFileName,Hash);
   FlowProfile.MigrateLegacy(legacy,target);
   foreach(var entry in hashes){Check(File.Exists(Path.Combine(target,entry.Key)) && Hash(Path.Combine(target,entry.Key))==entry.Value,"Legacy content copied exactly: "+entry.Key);Check(Hash(Path.Combine(legacy,entry.Key))==entry.Value,"Legacy source remains unchanged: "+entry.Key);}
   File.WriteAllText(Path.Combine(target,"workflows.json"),"newer-user-edit");FlowProfile.MigrateLegacy(legacy,target);
   Check(File.ReadAllText(Path.Combine(target,"workflows.json"))=="newer-user-edit","Migration never overwrites an existing new profile");
   Check(!Directory.GetDirectories(root,"*.migrate-*").Any(),"Atomic migration leaves no staging directory");
   string newer=Environment.GetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR"),older=Environment.GetEnvironmentVariable("JANUS_PROMPTS_DATA_DIR");
   try{Environment.SetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR",null);Environment.SetEnvironmentVariable("JANUS_PROMPTS_DATA_DIR",legacy);Check(FlowProfile.DataDirectory==Path.GetFullPath(legacy),"Legacy explicit data override remains supported");Environment.SetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR",target);Check(FlowProfile.DataDirectory==Path.GetFullPath(target),"New data override takes precedence over legacy");}
   finally{Environment.SetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR",newer);Environment.SetEnvironmentVariable("JANUS_PROMPTS_DATA_DIR",older);}
  }
  private static void Navigation(string root){
   string bundle=Path.Combine(root,"navigation-defaults.json");File.WriteAllText(bundle,new JavaScriptSerializer().Serialize(new[]{Definition("研究甲"),Definition("研究乙")}));
   var store=new WorkflowStore(Path.Combine(root,"navigation-user.json"),bundle,root);
   using(var form=new PromptComposer("研究甲",store.Templates(store.Load()).Where(t=>t.Tags.Contains("研究甲")).ToList(),"",new FillingPresetStore(Path.Combine(root,"navigation-presets.json")),store)){
    form.Opacity=0;form.Show();Application.DoEvents();
    var workflows=Field<ListBox>(form,"workflows");var templates=Field<ListBox>(form,"list");var preview=Field<TextBox>(form,"preview");
    Check(workflows.Items.Count==2 && templates.Items.Count==2,"Sidebar uses configured workflows and templates");
    Field<Dictionary<string,TextBox>>(form,"values")["任务"].Text="甲未发送草稿";preview.Text="甲手工预览";
    workflows.SelectedIndex=1;Application.DoEvents();
    Check(Field<FlowSelect>(form,"deliveryProject").Text=="研究乙","Switch selects the current workflow when several projects share a directory");
    Check(Field<string>(form,"group")=="研究乙" && Field<Dictionary<string,TextBox>>(form,"values")["任务"].Text=="研究乙","Workflow switch loads the target template values");
    Field<Dictionary<string,TextBox>>(form,"values")["任务"].Text="乙未发送草稿";preview.Text="乙手工预览";
    workflows.SelectedIndex=0;Application.DoEvents();
    Check(Field<Dictionary<string,TextBox>>(form,"values")["任务"].Text=="甲未发送草稿" && preview.Text=="甲手工预览","Switching back restores the exact draft and edited preview");
    templates.SelectedIndex=1;Field<Dictionary<string,TextBox>>(form,"values")["研究ID"].Text="RUN-TEST";workflows.SelectedIndex=1;workflows.SelectedIndex=0;Application.DoEvents();
    Check(templates.SelectedIndex==1 && Field<Dictionary<string,TextBox>>(form,"values")["研究ID"].Text=="RUN-TEST","Each workflow remembers its selected template and values");
    Field<TextBox>(form,"search").Text="乙";Check(workflows.Items.Count==1 && Field<string>(form,"group")=="研究甲","Workflow search does not replace the current task");Field<TextBox>(form,"search").Text="";
    Field<TextBox>(form,"templateSearch").Text="续接";Check(templates.Items.Count==1 && ((PromptTemplate)templates.Items[0]).Name=="续接研究","Template search remains available beside tabs");Field<TextBox>(form,"templateSearch").Text="";
    foreach(int width in new[]{1000,1120,1159,1160,1180,1440}){
     form.Size=new Size(FlowTheme.P(width),FlowTheme.P(820));form.PerformLayout();
     var client=Field<FlowSelect>(form,"deliveryClient");var project=Field<FlowSelect>(form,"deliveryProject");var paste=Field<FlowButton>(form,"paste");var send=Field<FlowButton>(form,"submit");var copy=Field<FlowButton>(form,"copy");
     var settings=Field<FlowButton>(form,"clientSettings");
     Check(!settings.Bounds.IntersectsWith(copy.Bounds),"Client settings and output actions remain separate at width "+width);
     Check(!client.Bounds.IntersectsWith(project.Bounds) && !copy.Bounds.IntersectsWith(send.Bounds) && !send.Bounds.IntersectsWith(paste.Bounds),"Target controls and actions do not overlap at width "+width);
     Check(paste.Right<form.ClientSize.Width && paste.Bottom<form.ClientSize.Height && Field<FlowCard>(form,"previewCard").Bottom<=client.Top,"Preview and footer remain within the window at width "+width);
     using(var image=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));image.Save(Path.Combine(root,"flowlaunch-"+width+".png"));}
    }
    form.ManageLibrary();var manager=Field<WorkflowManager>(form,"managementView");manager.Document.Workflows.Add(Definition("研究丙"));Check(manager.SaveAll() && form.ReturnToFilling(),"Same-window management can add workflows");
    Check(workflows.Items.Count==3,"Sidebar refreshes after managed workflow changes");
    workflows.SelectedIndex=1;Application.DoEvents();Check(Field<Dictionary<string,TextBox>>(form,"values")["任务"].Text=="乙未发送草稿" && preview.Text=="乙手工预览","Managing another workflow does not discard cached drafts");
    Check(Field<FlowButton>(form,"drag").Parent==Field<FlowCard>(form,"previewCard"),"Drag output remains available in the preview header");
   }
  }
  private static void CompactLauncher(string root) {
   using(var sphere=new DockSphere(FlowTheme.LoadCrest(),Path.Combine(root,"compact-position.txt"))) {
    Check(sphere.Size==new Size(FlowTheme.P(48),FlowTheme.P(48)),"Floating launcher uses a compact 48-pixel logical hit target");
    using(var image=sphere.RenderFrame())Check(image.Size==sphere.Size,"Floating launcher renders at its native window size");
    Point original=sphere.Location;
    foreach(int count in new[]{1,2,3,8,9}) {
     var names=Enumerable.Range(1,count).Select(i=>"工作流"+i).ToArray();
     using(var wheel=new WorkflowWheel(names,sphere)) {
      Check(wheel.Size==new Size(FlowTheme.P(208),FlowTheme.P(208)),"Expanded wheel stays compact for "+count+" workflows");
      Check(wheel.HitTest(new Point(FlowTheme.P(104),FlowTheme.P(104)))==-1 && wheel.HitTest(Point.Empty)==-1,"Center and transparent corners never select a workflow");
      for(int i=0;i<wheel.VisibleCount;i++) {
       double angle=(-90+i*360d/wheel.VisibleCount)*Math.PI/180;
       var target=new Point((int)Math.Round(wheel.Width*(104+66*Math.Cos(angle))/208d),(int)Math.Round(wheel.Height*(104+66*Math.Sin(angle))/208d));
       Check(wheel.HitTest(target)==i,"Compact segment remains clickable: "+count+"/"+i);
      }
      if(count==9) {
       wheel.TurnPage(1);Check(wheel.CurrentPage==1 && wheel.VisibleCount==1,"Overflow workflows remain available on page two");
       string chosen=null;wheel.Selected+=name=>chosen=name;
       typeof(WorkflowWheel).GetMethod("OnKeyDown",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(wheel,new object[]{new KeyEventArgs(Keys.D1)});
       Check(chosen==names[8],"Digit navigation chooses the correct workflow after paging");
       wheel.TurnPage(1);Check(wheel.CurrentPage==0 && wheel.VisibleCount==8,"Paging wraps to the first compact page");
      }
      using(var image=wheel.RenderFrame())Check(image.Size==wheel.Size,"Compact wheel rendering matches its hit-test coordinates");
     }
     Check(sphere.Location==original,"Closing a compact wheel restores the launcher position");
    }
   }
  }
  [STAThread]static int Main(string[] args){try{Application.EnableVisualStyles();Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);string root=Path.Combine(args[0],"flowlaunch-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);Migration(root);Navigation(root);CompactLauncher(root);Console.WriteLine("PASS: "+checks+" FlowLaunch navigation/migration/compact-launcher checks; isolated data only; no installed application changes.");return 0;}catch(Exception e){Console.Error.WriteLine(e);return 1;}}
 }
}