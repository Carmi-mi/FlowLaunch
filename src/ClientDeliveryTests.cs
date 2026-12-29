using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class ClientDeliveryTests
    {
        private static int checks;
        private static void Check(bool value,string name) { if(!value)throw new Exception(name);checks++; }
        private sealed class Session : IClientDeliverySession
        {
            internal readonly List<string> Events=new List<string>();
            internal bool Cold,Select=true,Search=true,Picker=true,WorkspaceReady=true,ModeReady=true,ComposerReady=true,CancelConfirmation,FailReady,FailKey;
            internal string Sent,Body,SelectedPath,SelectedName,ConfirmedName;
            public bool ColdStart { get {return Cold;} }
            public Task Ready(){Events.Add("ready");if(FailReady)throw new InvalidOperationException("fixture ready failed");return Task.FromResult(0);}
            public Task<bool> WaitForWorkspaceReady(){Events.Add("workspace-ready");return Task.FromResult(WorkspaceReady);}
            public Task<bool> WaitForCodexReady(bool emptyComposer){Events.Add(emptyComposer?"codex-composer":"codex-mode");return Task.FromResult(emptyComposer?ComposerReady:ModeReady);}
            public Task<bool> SelectNoProject(string label){throw new Exception("Project route cannot detach the project");}
            public Task<bool> WaitForConversationReady(){Events.Add("conversation-ready");return Task.FromResult(ComposerReady);}
            public Task ConfirmConversation(bool startupBlocked){Events.Add("confirm-conversation:"+startupBlocked);if(CancelConfirmation)throw new InvalidOperationException("cancelled");return Task.FromResult(0);}
            public Task Key(string key){Events.Add("key:"+key);if(FailKey)throw new InvalidOperationException("fixture focus changed");return Task.FromResult(0);}
            public Task<bool> FilterProjects(string text){Events.Add("filter:"+text);return Task.FromResult(Search);}
            public Task<bool> OpenComposerProjectPicker(){Events.Add("composer-picker");return Task.FromResult(Picker);}
            public Task Wait(int ms){Events.Add("wait");return Task.FromResult(0);}
            public Task<bool> SelectProject(string path,string name){Events.Add("select");SelectedPath=path;SelectedName=name;return Task.FromResult(Select);}
            public Task ConfirmProject(string path,bool newChat,string name){Events.Add("confirm:"+newChat);ConfirmedName=name;if(CancelConfirmation)throw new InvalidOperationException("cancelled");return Task.FromResult(0);}
            public Task NewChat(){Events.Add("new-chat");return Task.FromResult(0);}
            public Task PasteBody(string text,string paste,string send,int delay){Events.Add("body");Body=text;Sent=send;return Task.FromResult(0);}
        }
        private static async Task Run(string folder)
        {
            Console.WriteLine("Client checks: workflow state transitions");
            var profiles=ClientProfileStore.Defaults();ClientProfileStore.Validate(profiles);Check(profiles.Count==3,"three validated defaults");
            foreach(var p in profiles)foreach(bool cold in new[]{false,true})foreach(bool send in new[]{false,true})foreach(bool selected in new[]{false,true}) {
                var s=new Session {Cold=cold,Select=selected};await ClientDelivery.Run(s,p,folder,"正文\r\n{{literal}} 🧭","Ctrl+V",send,"Enter",300);
                Check(s.Sent==(send&&selected?"Enter":null),p.id+" automatic project send gate");
                Check(s.Body=="正文\r\n{{literal}} 🧭",p.id+" exact body");
                Check(s.Events.Last()=="body",p.id+" body last");
                if(cold) {
                    Check(s.Events.Contains("workspace-ready"),p.id+" cold workspace readiness checked");
                    Check(s.Events.IndexOf("workspace-ready")<s.Events.IndexOf("select"),p.id+" readiness precedes project navigation");
                    Check(selected?!s.Events.Any(e=>e.StartsWith("confirm:")):s.Events.Any(e=>e.StartsWith("confirm:")),p.id+" cold unique project skips confirmation, missing project falls back");
                } else Check(!s.Events.Contains("workspace-ready"),p.id+" warm session skips startup polling");
                if(p.id=="codex_desktop") {
                    Check(s.Events.IndexOf("key:Alt+3")<s.Events.IndexOf("codex-mode") && s.Events.IndexOf("codex-mode")<s.Events.IndexOf("new-chat"),"Codex mode readiness precedes new chat");
                    Check(s.Events.IndexOf("new-chat")<s.Events.IndexOf("codex-composer") && s.Events.IndexOf("codex-composer")<s.Events.IndexOf("key:"+p.openProjectKey),"Codex waits for empty composer before project picker");
                    Check(s.Events.IndexOf("new-chat")<s.Events.IndexOf("key:"+p.openProjectKey),"Codex new composer before picker");
                    Check(s.Events.Count(e=>e=="new-chat")==1,"Codex creates only one draft");
                } else if(p.id=="zcode_desktop") {
                    Check(!s.Events.Contains("key:Ctrl+O") && s.Events.Any(e=>e.StartsWith("filter:")),"ZCode searches project menu without folder dialog");
                    Check(s.Events.IndexOf("new-chat")<s.Events.IndexOf("composer-picker") && s.Events.Count(e=>e=="new-chat")==1,"ZCode opens project menu in one new draft");
                    Check(selected?!s.Events.Any(e=>e.StartsWith("confirm:")):s.Events.Contains("confirm:False"),"ZCode selection avoids additional confirmation or a second draft");
                } else {
                    Check(!s.Events.Contains("new-chat"),"Antigravity project selection already creates chat");
                    Check(s.Events.Contains("key:Ctrl+L"),"Antigravity focuses composer");
                }
            }
            foreach(bool cold in new[]{false,true})foreach(bool modeReady in new[]{false,true}) {
                var s=new Session {Cold=cold,ModeReady=modeReady,ComposerReady=false,CancelConfirmation=true};bool cancelled=false;
                try {await ClientDelivery.Run(s,profiles.Single(p=>p.id=="codex_desktop"),folder,"不得投递","Ctrl+V",true,"Enter",100);}catch(InvalidOperationException){cancelled=true;}
                Check(cancelled && s.Body==null && s.Sent==null,"Codex readiness failure cancellation blocks body and send");
                Check(!s.Events.Any(e=>e.StartsWith("filter:")) && !s.Events.Contains("select") && !s.Events.Contains("key:Ctrl+Alt+Shift+O"),"Codex not-ready state never opens project picker or writes project query");
                Check(s.Events.Count(e=>e=="new-chat")== (modeReady?1:0),"Codex starts at most one draft after confirmed mode readiness");
            }
            Console.WriteLine("Client checks: manual handoff always suppresses send");
            foreach(var p in profiles)foreach(bool cold in new[]{false,true})foreach(bool cancel in new[]{false,true})foreach(bool searchFails in new[]{false,true}) {
                var s=new Session {Cold=cold,Select=false,Search=!searchFails,CancelConfirmation=cancel};bool cancelled=false;
                try {await ClientDelivery.Run(s,p,folder,"手动确认测试正文","Ctrl+V",true,"Enter",100,"Fixture");}catch(InvalidOperationException){cancelled=true;}
                Check(cancelled==cancel && s.Events.Any(e=>e.StartsWith("confirm:")),p.id+" failed search/selection requires manual handoff");
                Check(s.Sent==null,p.id+" manual handoff cannot retain the send request");
                Check(cancel?s.Body==null:s.Body=="手动确认测试正文" && s.Events.Count(e=>e=="body")==1,p.id+" confirmation pastes once; cancellation never pastes");
            }
            foreach(bool cold in new[]{false,true})foreach(bool modeReady in new[]{false,true}) {
                var s=new Session {Cold=cold,ModeReady=modeReady,ComposerReady=false};
                await ClientDelivery.Run(s,profiles.Single(p=>p.id=="codex_desktop"),folder,"Codex readiness handoff","Ctrl+V",true,"Ctrl+Enter",100);
                Check(s.Sent==null && s.Body=="Codex readiness handoff" && s.Events.Any(e=>e.StartsWith("confirm:")),"Codex accepted mode/draft readiness handoff is paste-only");
            }
            var zcodeMenu=new Session {Picker=false};
            await ClientDelivery.Run(zcodeMenu,profiles.Single(p=>p.id=="zcode_desktop"),folder,"menu handoff","Ctrl+V",true,"Shift+Enter",100);
            Check(zcodeMenu.Sent==null && zcodeMenu.Body=="menu handoff","Unavailable project menu cannot retain send after confirmation");
            var customProfile=ClientProfileStore.Defaults().Single(p=>p.id=="zcode_desktop");customProfile.openFolderKey="Ctrl+Shift+O";
            var folderHandoff=new Session {Select=false};
            await ClientDelivery.Run(folderHandoff,customProfile,folder,"folder handoff","Ctrl+V",true,"Alt+Enter",100);
            Check(folderHandoff.Sent==null && folderHandoff.Body=="folder handoff","Custom folder route is paste-only after manual confirmation");
            int polls=0;var pending=new TaskCompletionSource<int>();var clock=System.Diagnostics.Stopwatch.StartNew();
            Check(NativeClientSession.WorkspaceTimeout("codex_desktop",true)==60000,"Codex cold workspace receives time for delayed local initialization");
            Check(NativeClientSession.WorkspaceTimeout("codex_desktop",false)==20000,"Existing Codex workspace retains its bounded wait");
            Check(profiles.Where(p=>p.id!="codex_desktop").All(p=>NativeClientSession.WorkspaceTimeout(p.id,true)==20000),"Other client startup wait budgets remain unchanged");
            int timeout=await NativeClientSession.WaitForUiState(()=>{polls++;return pending.Task;},()=>{},220);
            Check(timeout==0 && polls==1 && clock.ElapsedMilliseconds<2000,"Unresponsive accessibility read times out without starting overlapping reads");
            int beats=0;bool stopped=false;
            try {await NativeClientSession.WaitForUiState(()=>pending.Task,()=>{if(++beats==2)throw new InvalidOperationException("cancelled");},2000);}catch(InvalidOperationException){stopped=true;}
            Check(stopped && beats==2,"Cancellation remains responsive while accessibility read is pending");
            var states=new Queue<int>(new[]{1,0,1,1});int scans=0;
            Check(await NativeClientSession.WaitForUiState(()=>{scans++;return Task.FromResult(states.Dequeue());},()=>{},2000)==1 && scans==4,"Readiness requires consecutive successful snapshots");
            states=new Queue<int>(new[]{1,2});
            Check(await NativeClientSession.WaitForUiState(()=>Task.FromResult(states.Dequeue()),()=>{},2000)==2,"A startup blocker overrides an earlier ready snapshot");
            Check(NativeClientSession.IsCodexModeSwitch("切换模式，当前模式：ChatGPT",false) && !NativeClientSession.IsCodexModeSwitch("切换模式，当前模式：ChatGPT",true),"ChatGPT mode permits startup navigation but cannot authorize Codex actions");
            Check(NativeClientSession.IsCodexModeSwitch("切换模式，当前模式：Codex",true) && NativeClientSession.IsCodexModeSwitch("Switch mode, current mode: Codex",true),"Codex mode recognizes observed Chinese and English labels");
            Check(!NativeClientSession.IsCodexModeSwitch("聊天提到 Codex",false),"Conversation text does not prove mode readiness");
            Console.WriteLine("Client checks: blocked and unrecognized startup");
            foreach(var p in profiles)foreach(bool cancel in new[]{false,true}) {
                var s=new Session {Cold=true,WorkspaceReady=false,CancelConfirmation=cancel};bool cancelled=false;
                try{await ClientDelivery.Run(s,p,folder,"body","Ctrl+V",true,"Enter",100,"ARGUS");}catch(InvalidOperationException){cancelled=true;}
                Check(cancelled==cancel,p.id+" startup confirmation cancellation is preserved");
                Check(s.Events.Contains("confirm:True") && s.ConfirmedName=="ARGUS",p.id+" blocked startup asks user to prepare the project");
                Check(!s.Events.Take(s.Events.IndexOf("confirm:True")).Any(e=>e=="select" || e=="new-chat" || e.StartsWith("key:") || e.StartsWith("filter:")),p.id+" no navigation before blocked startup confirmation");
                Check(s.Sent==null && (cancel?s.Body==null:s.Body=="body"),p.id+" blocked startup never sends, cancellation never pastes");
            }
            foreach(string name in new[]{"新建任务","New task","新对话","New chat"})Check(NativeClientSession.IsWorkspaceAction(name),"workspace action recognized");
            foreach(string name in new[]{"登录","Sign in","Restart to update","信任此工作区"})Check(NativeClientSession.IsStartupAction(name),"startup action requires attention");
            foreach(string name in new[]{"聊天中提到登录","How to Sign in","更新了研究报告","搜索项目",""})Check(!NativeClientSession.IsStartupAction(name) && !NativeClientSession.IsWorkspaceAction(name),"unrelated labels do not establish startup state");
            foreach(var p in profiles) {
                var s=new Session {Search=false};await ClientDelivery.Run(s,p,folder,"body","Ctrl+V",false,"Enter",100);
                Check(!s.Events.Contains("select") && s.Events.Any(e=>e.StartsWith("confirm:")),"unidentified search cannot authorize Enter");
            }
            var zcode=profiles.Single(p=>p.id=="zcode_desktop");
            var unavailablePicker=new Session {Picker=false};await ClientDelivery.Run(unavailablePicker,zcode,folder,"body","Ctrl+V",false,"Enter",100);
            Check(!unavailablePicker.Events.Any(e=>e.StartsWith("filter:")) && !unavailablePicker.Events.Contains("select") && unavailablePicker.Events.Contains("confirm:False"),"unavailable composer menu cannot receive project query or selection");
            zcode.openFolderKey="Ctrl+O";Check(ClientDelivery.UsesZCodeComposer(zcode),"legacy saved ZCode default also uses project menu");
            zcode.openFolderKey="Ctrl+Shift+O";Check(!ClientDelivery.UsesZCodeComposer(zcode),"explicit custom folder shortcut preserved");
            var customFolder=new Session();await ClientDelivery.Run(customFolder,zcode,folder,"body","Ctrl+V",false,"Enter",100);
            Check(customFolder.Events.Contains("key:Ctrl+Shift+O") && !customFolder.Events.Contains("composer-picker"),"explicit custom folder shortcut still executes");
            zcode.openFolderKey=null;
            foreach(bool failReady in new[]{true,false}) {
                var s=new Session {FailReady=failReady,FailKey=!failReady};bool failed=false;
                try{await ClientDelivery.Run(s,profiles[0],folder,"body","Ctrl+V",true,"Enter",100);}catch(InvalidOperationException){failed=true;}
                Check(failed && s.Body==null,"focus/launch failure cannot paste or send");
            }
            foreach(string body in new[]{"","\0",new string('x',1000001)}) {
                var s=new Session();bool failed=false;try{await ClientDelivery.Run(s,profiles[0],folder,body,"Ctrl+V",true,"Enter",100);}catch(ArgumentException){failed=true;}
                Check(failed && s.Events.Count==0,"invalid body fails before activation");
            }
            Check(NativeClientSession.ExactPath("ARGUS\nD:\\work\\ARGUS",@"D:\work\ARGUS"),"exact full path evidence");
            Check(!NativeClientSession.ExactPath(@"D:\work\ARGUS2",@"D:\work\ARGUS"),"prefix collision rejected");
            Check(!NativeClientSession.ExactPath(@"C:\D:\work\ARGUS",@"D:\work\ARGUS"),"path substring rejected");
            Console.WriteLine("Client checks: project name matching without client paths");
            Check(NativeClientSession.ProjectNameMatches("ARGUS","ARGUS"),"name alone suffices");
            Check(NativeClientSession.ProjectNameMatches("  argus  \r\nother details","ARGUS"),"trimmed case-insensitive first line");
            Check(NativeClientSession.ProjectNameMatches("\r\n ARGUS \r\nD:\\other","ARGUS"),"secondary path is not required or compared");
            Check(NativeClientSession.ProjectNameMatches("中文项目 空格","中文项目 空格"),"Chinese name and internal spaces");
            Check(NativeClientSession.ProjectNameMatches("Cafe\u0301","Caf\u00e9"),"Unicode canonical equivalents");
            foreach(string label in new[]{"ARGUS2","MY ARGUS","ARGUS archive","ARGUS-old",@"D:\work\ARGUS","Other\nARGUS","",null})
                Check(!NativeClientSession.ProjectNameMatches(label,"ARGUS"),"partial or absent project name rejected");
            Check(!NativeClientSession.ProjectNameMatches("ARGUS"," "),"empty requested name rejected");
            Check(NativeClientSession.UniqueProjectIndex(new[]{"ARGUS2","ARGUS","Other"},"ARGUS")==1,"unique exact name beats prefix");
            Check(NativeClientSession.UniqueProjectIndex(new[]{"ARGUS\nD:\\one","argus\nE:\\two"},"ARGUS")==-1,"duplicate names require confirmation regardless of paths");
            Check(NativeClientSession.UniqueProjectIndex(new[]{"ARGUS2","Other"},"ARGUS")==-1,"missing exact name requires confirmation");
            Check(NativeClientSession.UniqueProjectIndex(new string[0],"ARGUS")==-1,"unavailable items require confirmation");
            Check(ClientDelivery.ProjectName(folder+Path.DirectorySeparatorChar)==new DirectoryInfo(folder).Name,"directory name fallback");
            foreach(var p in profiles)foreach(bool cold in new[]{false,true})foreach(bool selected in new[]{false,true}) {
                var s=new Session {Cold=cold,Select=selected};
                await ClientDelivery.Run(s,p,folder,"body","Ctrl+V",false,"Enter",100,"  自定义项目名  ");
                if(!string.IsNullOrEmpty(p.openProjectKey) || ClientDelivery.UsesZCodeComposer(p))Check(s.Events.Contains("filter:自定义项目名"),"search uses configured name instead of directory name");
                Check(s.SelectedPath==folder && s.SelectedName=="自定义项目名","project selection retains local path and configured name separately");
                if(!selected)Check(s.ConfirmedName=="自定义项目名","manual fallback displays configured project name");
                else Check(!s.Events.Any(e=>e.StartsWith("confirm:")),"successful name selection skips project confirmation");
            }
            foreach(string key in new[]{"Ctrl+Shift+K","Ctrl+Alt+Shift+O","Alt+3","Ctrl+L","Ctrl+O","Ctrl+N","Enter","Ctrl+Shift+V","Shift+Insert","Ctrl+Shift+/"}) {
                var balance=new Dictionary<ushort,int>();foreach(var input in AgentDelivery.NavigationChord(key)) {
                    ushort code=input.Data.Keyboard.Key;if(!balance.ContainsKey(code))balance[code]=0;balance[code]+=input.Data.Keyboard.Flags==0?1:-1;Check(balance[code]>=0,"key-down before release");
                }Check(balance.Values.All(v=>v==0),"every synthetic key released");
            }
            foreach(string key in new[]{"Ctrl+Ctrl+K","Win+R","ctrl+k","Ctrl+","Shift","Ctrl+Quit"}) {bool rejected=false;try{AgentDelivery.NavigationChord(key);}catch(ArgumentException){rejected=true;}Check(rejected,"invalid shortcut rejected");}
            string temp=Path.Combine(folder,"clients-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
            Console.WriteLine("Client checks: isolated profile persistence");
            var store=new ClientProfileStore(Path.Combine(temp,"profiles.json"));store.Save(profiles);profiles[0].displayName="中文客户端";store.Save(profiles);
            Check(store.Load()[0].displayName=="中文客户端","UTF-8 config round trip");Check(File.Exists(store.FilePath+".bak"),"profile backup preserved");
            string saved=File.ReadAllText(store.FilePath);profiles[0].newChatKey="Ctrl+Ctrl+N";bool blocked=false;try{store.Save(profiles);}catch(ArgumentException){blocked=true;}
            Check(blocked && File.ReadAllText(store.FilePath)==saved,"invalid config cannot overwrite saved profiles");
            Console.WriteLine("Client checks: read-only installed client discovery");
            var snapshot=ClientProfileStore.Defaults().Select(p=>new {p.id,launch=ClientDiscovery.Resolve(p).Description,windows=ClientWindows.Find(p).Select(w=>new {handle=w.Handle.ToInt64(),w.Pid,w.Title,w.Executable}).ToArray()}).ToArray();
            File.WriteAllText(Path.Combine(folder,"client-discovery.json"),new JavaScriptSerializer().Serialize(snapshot));
            Check(snapshot.Length==3 && snapshot.All(p=>!string.IsNullOrEmpty(p.launch)),"Discovery reports all three clients, including missing installations, without launching");
            Check(snapshot.First(p=>p.id=="codex_desktop").launch=="未发现，请指定启动入口" || snapshot.First(p=>p.id=="codex_desktop").launch.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || snapshot.First(p=>p.id=="codex_desktop").launch.StartsWith("OpenAI.Codex_"),"Installed Store Codex uses a stable AUMID when available");
            Check(ClientWindows.Choose(new List<ClientWindow>())==null,"no window requires launch");
            bool ambiguous=false;try{ClientWindows.Choose(new List<ClientWindow>{new ClientWindow{Handle=new IntPtr(11)},new ClientWindow{Handle=new IntPtr(12)}});}catch(InvalidOperationException){ambiguous=true;}
            Check(ambiguous,"ambiguous windows never chosen by area");
            var uiRoot=Path.Combine(temp,"中文项目 空格");Directory.CreateDirectory(uiRoot);
            Console.WriteLine("Client checks: rendered local UI fixtures");
            string bundle=Path.Combine(temp,"workflows.json");
            var fixtureWorkflow=new PromptWorkflows.WorkflowDefinition {
                name="TEST",directory=uiRoot,
                templates=new[]{new PromptWorkflows.WorkflowTemplate{id="fixture",name="测试提示词",content="原样正文 {{任务}}"}}
            };
            File.WriteAllText(bundle,new JavaScriptSerializer().Serialize(new[]{fixtureWorkflow}));
            var workflows=new WorkflowStore(Path.Combine(temp,"unused.json"),bundle,temp);
            var library=workflows.Load();var templates=workflows.Templates(library);
            using(var composer=new PromptComposer("TEST",templates,uiRoot,new FillingPresetStore(Path.Combine(temp,"presets.json")),workflows)) {
                composer.Opacity=0;composer.Show();Application.DoEvents();composer.PerformLayout();
                var flags=BindingFlags.NonPublic|BindingFlags.Instance;
                var client=(FlowSelect)typeof(PromptComposer).GetField("deliveryClient",flags).GetValue(composer);
                var project=(FlowSelect)typeof(PromptComposer).GetField("deliveryProject",flags).GetValue(composer);
                var preview=(TextBox)typeof(PromptComposer).GetField("preview",flags).GetValue(composer);
                Check(client.Items.Count==4 && client.SelectedIndex==0,"manual plus three client choices, manual default");
                Check(!project.Enabled && ((DeliveryProject)project.SelectedItem).Path==uiRoot,"current workflow project default");
                string before=preview.Text;
                for(int i=1;i<4;i++){client.SelectedIndex=i;Check(project.Enabled && preview.Text==before,"client choice preserves exact preview");}
                foreach(int width in new[]{1120,960}) {
                    composer.Size=new Size(FlowTheme.P(width),FlowTheme.P(width==1120?820:720));composer.PerformLayout();
                    var settings=(Control)typeof(PromptComposer).GetField("clientSettings",flags).GetValue(composer);
                    var previewCard=(Control)typeof(PromptComposer).GetField("previewCard",flags).GetValue(composer);
                    Check(!client.Bounds.IntersectsWith(project.Bounds) && !project.Bounds.IntersectsWith(settings.Bounds),"client/project/settings do not overlap");
                    Check(previewCard.Bottom<client.Top && settings.Right<=composer.ClientSize.Width,"target row fits below preview");
                    using(var bitmap=new Bitmap(composer.Width,composer.Height)){composer.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(folder,"client-composer-"+width+".png"));}
                }
            }
            using(var settings=new ClientSettingsDialog(ClientProfileStore.Defaults())) {
                settings.Opacity=0;settings.Show();Application.DoEvents();settings.PerformLayout();
                using(var bitmap=new Bitmap(settings.Width,settings.Height)){settings.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(folder,"client-settings.png"));}
                Check(!settings.TopMost,"client settings use normal window layer");
            }
            foreach(bool blockedStartup in new[]{false,true})using(var notice=new ProjectHandoff("Fixture",uiRoot,blockedStartup,"Fixture")) {
                Check(notice.Controls.OfType<Label>().Single().Text.Contains("仅粘贴"),"Every project handoff states paste-only behavior");
            }
            using(var handoff=new ProjectHandoff("ZCode",uiRoot,true,"自定义项目名")) {
                handoff.Opacity=0;handoff.Show();Application.DoEvents();handoff.PerformLayout();
                using(var bitmap=new Bitmap(handoff.Width,handoff.Height)){handoff.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(folder,"client-project-confirm.png"));}
                Check(handoff.Controls.OfType<Label>().Single().Text.Contains(uiRoot),"project handoff shows full directory");
                Check(handoff.Controls.OfType<Label>().Single().Text.Contains("项目：自定义项目名"),"project handoff shows configured name");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try { Run(Path.GetFullPath(args[0])).GetAwaiter().GetResult();Console.WriteLine("PASS: "+checks+" client delivery checks; no client launches, restarts or real messages.");return 0; }
            catch(Exception e){Console.Error.WriteLine(e);return 1;}
        }
    }
}
