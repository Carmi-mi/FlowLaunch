using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Automation;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FlowLaunch
{
    internal sealed class ClientProfile
    {
        public string id { get; set; }
        public string displayName { get; set; }
        public string[] processNames { get; set; }
        public string exePath { get; set; }
        public string appUserModelId { get; set; }
        public string ensureModeKey { get; set; }
        public string openProjectKey { get; set; }
        public string openFolderKey { get; set; }
        public string newChatKey { get; set; }
        public string focusInputKey { get; set; }
        public string sendKey { get; set; }
        public bool projectSelectCreatesNewChat { get; set; }
        public int coldStartExtra { get; set; }
        public int afterShortcut { get; set; }
        public int afterProjectSelect { get; set; }
        public override string ToString() { return displayName; }
    }
    internal sealed class ClientProfileDocument
    {
        public int version { get; set; }
        public List<ClientProfile> clientProfiles { get; set; }
    }
    internal sealed class ClientProfileStore
    {
        internal readonly string FilePath;
        internal ClientProfileStore(string path) { FilePath = Path.GetFullPath(path); }
        internal static ClientProfileStore Default { get { return new ClientProfileStore(Path.Combine(FlowProfile.DataDirectory, "clientProfiles.json")); } }
        internal static List<ClientProfile> Defaults()
        {
            return new List<ClientProfile> {
                new ClientProfile { id="antigravity_app", displayName="Antigravity", processNames=new[]{"Antigravity"}, openProjectKey="Ctrl+Shift+K", newChatKey="Ctrl+N", focusInputKey="Ctrl+L", sendKey="Enter", projectSelectCreatesNewChat=true, coldStartExtra=3000, afterShortcut=500, afterProjectSelect=800 },
                new ClientProfile { id="codex_desktop", displayName="Codex", processNames=new[]{"ChatGPT","Codex"}, ensureModeKey="Alt+3", openProjectKey="Ctrl+Alt+Shift+O", newChatKey="Ctrl+N", sendKey="Enter", coldStartExtra=3500, afterShortcut=500, afterProjectSelect=800 },
                new ClientProfile { id="zcode_desktop", displayName="ZCode", processNames=new[]{"ZCode"}, newChatKey="Ctrl+N", sendKey="Enter", coldStartExtra=3000, afterShortcut=500, afterProjectSelect=800 }
            };
        }
        internal List<ClientProfile> Load()
        {
            if (!File.Exists(FilePath)) return Defaults();
            var doc = new JavaScriptSerializer().Deserialize<ClientProfileDocument>(File.ReadAllText(FilePath, Encoding.UTF8));
            if (doc == null || doc.version != 1) throw new IOException("客户端设置版本不受支持，原文件已保留。");
            Validate(doc.clientProfiles); return doc.clientProfiles;
        }
        internal static void Validate(List<ClientProfile> profiles)
        {
            if (profiles == null || profiles.Count != 3 || profiles.Any(p=>p==null) || profiles.Select(p => p.id).Distinct().Count() != 3 || !profiles.Select(p => p.id).OrderBy(v=>v).SequenceEqual(Defaults().Select(p=>p.id).OrderBy(v=>v))) throw new ArgumentException("客户端设置须包含三个独立客户端。");
            foreach (var p in profiles)
            {
                if (string.IsNullOrWhiteSpace(p.displayName) || p.processNames == null || p.processNames.Length == 0 || p.processNames.Any(n=>string.IsNullOrWhiteSpace(n) || n.IndexOfAny(new[]{'\\','/','"'})>=0 || n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("客户端进程名不正确。");
                foreach (var key in new[]{p.ensureModeKey,p.openProjectKey,p.openFolderKey,p.newChatKey,p.focusInputKey,p.sendKey}) if (!string.IsNullOrWhiteSpace(key)) AgentDelivery.NavigationChord(key);
                if (string.IsNullOrWhiteSpace(p.newChatKey) || string.IsNullOrWhiteSpace(p.sendKey) || (!ClientDelivery.UsesZCodeComposer(p) && string.IsNullOrWhiteSpace(p.openProjectKey) && string.IsNullOrWhiteSpace(p.openFolderKey))) throw new ArgumentException("请填写项目入口、新建会话和发送快捷键。");
                if(!new[]{"Enter","Ctrl+Enter","Shift+Enter","Alt+Enter"}.Contains(p.sendKey))throw new ArgumentException("发送键应为 Enter、Ctrl+Enter、Shift+Enter 或 Alt+Enter。");
                if (p.coldStartExtra < 2500 || p.coldStartExtra > 15000 || p.afterShortcut < 100 || p.afterShortcut > 3000 || p.afterProjectSelect < 100 || p.afterProjectSelect > 5000) throw new ArgumentException("客户端等待时间不在有效范围内。");
                if (!string.IsNullOrWhiteSpace(p.exePath) && (!Path.IsPathRooted(p.exePath) || !p.exePath.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("启动路径应为 EXE 绝对路径。");
                if (!string.IsNullOrWhiteSpace(p.appUserModelId) && !System.Text.RegularExpressions.Regex.IsMatch(p.appUserModelId, @"^[A-Za-z0-9._-]+![A-Za-z0-9._-]+$")) throw new ArgumentException("应用启动标识不正确。");
            }
        }
        internal void Save(List<ClientProfile> profiles)
        {
            Validate(profiles); Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            string temp = FilePath+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(new ClientProfileDocument { version=1, clientProfiles=profiles }), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, FilePath+".bak"); else File.Move(temp,FilePath);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
    internal sealed class ClientWindow
    {
        internal IntPtr Handle;
        internal uint Pid;
        internal string Title, Executable;
        internal bool WasColdStart;
        public override string ToString() { return Title+" · PID "+Pid; }
    }
    internal sealed class ClientLaunchEntry
    {
        internal string Executable, AppId;
        internal bool Available { get { return !string.IsNullOrEmpty(AppId) || (!string.IsNullOrEmpty(Executable) && File.Exists(Executable)); } }
        internal string Description { get { return AppId ?? Executable ?? "未发现，请指定启动入口"; } }
    }
    internal static class ClientWindows
    {
        private delegate bool EnumProc(IntPtr hwnd, IntPtr lparam);
        [StructLayout(LayoutKind.Sequential)] private struct RECT { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr value);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("kernel32.dll", SetLastError=true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref uint length);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        internal static string ImagePath(uint pid)
        {
            IntPtr process=OpenProcess(0x1000,false,pid); if(process==IntPtr.Zero)return null;
            try { var text=new StringBuilder(32768); uint length=32768;return QueryFullProcessImageName(process,0,text,ref length)?text.ToString():null; }
            finally { CloseHandle(process); }
        }
        internal static List<ClientWindow> Find(ClientProfile profile)
        {
            var pids = new HashSet<uint>();
            foreach(string name in profile.processNames) foreach(var process in Process.GetProcessesByName(name)) using(process) { pids.Add((uint)process.Id); }
            var result=new List<ClientWindow>();
            EnumWindows(delegate(IntPtr hwnd,IntPtr unused) {
                if(!IsWindowVisible(hwnd) || GetWindow(hwnd,4)!=IntPtr.Zero)return true;
                uint pid;GetWindowThreadProcessId(hwnd,out pid);if(!pids.Contains(pid))return true;
                // Electron's native file dialogs can have no owner. They are not
                // additional client main windows, even when left open separately.
                var cls=new StringBuilder(100);GetClassName(hwnd,cls,cls.Capacity);if(cls.ToString()=="#32770")return true;
                var text=new StringBuilder(512);GetWindowText(hwnd,text,text.Capacity);RECT r;
                if(text.Length==0 || !GetWindowRect(hwnd,out r))return true;
                if(!IsIconic(hwnd) && (r.Right-r.Left<400 || r.Bottom-r.Top<250))return true;
                result.Add(new ClientWindow { Handle=hwnd,Pid=pid,Title=text.ToString(),Executable=ImagePath(pid) });return true;
            },IntPtr.Zero);
            return result;
        }
        internal static ClientWindow Choose(List<ClientWindow> windows)
        {
            if(windows.Count==0)return null;
            if(windows.Count==1)return windows[0];
            var foreground=windows.FirstOrDefault(w=>w.Handle==AgentDelivery.GetForegroundWindow());
            if(foreground!=null)return foreground;
            throw new InvalidOperationException("该客户端有多个主窗口，请先前置要使用的窗口，再从 FlowLaunch 发起投递。");
        }
        private static async Task<ClientWindow> ChooseForDelivery(Form owner,List<ClientWindow> windows)
        {
            if(windows.Count<2)return Choose(windows);
            using(var form=new Form { Text="FlowLaunch · 启流 · 选择客户端窗口",Size=new Size(FlowTheme.P(660),FlowTheme.P(190)),StartPosition=FormStartPosition.CenterScreen,BackColor=FlowTheme.Background,ForeColor=FlowTheme.Ink,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false }) {
                FlowTheme.DarkWindow(form);
                var choice=new FlowSelect { AccessibleName="客户端主窗口",Bounds=new Rectangle(FlowTheme.P(20),FlowTheme.P(20),FlowTheme.P(600),FlowTheme.P(38)) };choice.Items.AddRange(windows.Cast<object>().ToArray());
                var use=new FlowButton("使用此窗口") { Primary=true,DialogResult=DialogResult.OK,Enabled=false,Bounds=new Rectangle(FlowTheme.P(470),FlowTheme.P(78),FlowTheme.P(150),FlowTheme.P(36)) };
                var cancel=new FlowButton("取消") { DialogResult=DialogResult.Cancel,Bounds=new Rectangle(FlowTheme.P(350),FlowTheme.P(78),FlowTheme.P(100),FlowTheme.P(36)) };
                choice.SelectedIndexChanged+=delegate{use.Enabled=choice.SelectedIndex>=0;};form.Controls.Add(choice);form.Controls.Add(use);form.Controls.Add(cancel);form.CancelButton=cancel;
                if(await InlinePages.ShowAsync(owner,form)!=DialogResult.OK)throw new HandoffCancelled();
                return choice.SelectedItem as ClientWindow;
            }
        }
        internal static void Check(ClientWindow target)
        {
            uint pid; GetWindowThreadProcessId(target.Handle,out pid);
            if(pid!=target.Pid || AgentDelivery.GetForegroundWindow()!=target.Handle || !IsWindowVisible(target.Handle)) throw new InvalidOperationException("目标窗口或焦点已变化，已停止自动操作。");
        }
        internal static async Task Activate(ClientWindow target)
        {
            if(IsIconic(target.Handle))ShowWindow(target.Handle,9);
            SetForegroundWindow(target.Handle);await Task.Delay(150);Check(target);
        }
        internal static async Task Pause(Form owner, int milliseconds)
        {
            var elapsed=Stopwatch.StartNew();
            while(elapsed.ElapsedMilliseconds<milliseconds) { AgentDelivery.EnsureNotCancelled(owner); await Task.Delay(Math.Min(30,Math.Max(1,milliseconds-(int)elapsed.ElapsedMilliseconds))); }
        }
        internal static async Task<ClientWindow> EnsureReady(Form owner, ClientProfile profile, ClientLaunchEntry launch)
        {
            var target=await ChooseForDelivery(owner,Find(profile)); bool cold=target==null;
            if(target==null) {
                if(!launch.Available)throw new InvalidOperationException("未找到 "+profile.displayName+" 的启动入口，请打开客户端设置。");
                if(!string.IsNullOrEmpty(launch.AppId)) Process.Start(new ProcessStartInfo("explorer.exe", "shell:AppsFolder\\"+launch.AppId) { UseShellExecute=true });
                else Process.Start(new ProcessStartInfo(launch.Executable) { UseShellExecute=true });
                var timer=Stopwatch.StartNew();
                while(target==null && timer.ElapsedMilliseconds<30000) { await Pause(owner,200); target=await ChooseForDelivery(owner,Find(profile)); }
                if(target==null)throw new TimeoutException("等待客户端主窗口超时，填写内容已保留。");
                await Pause(owner,profile.coldStartExtra);
            }
            target.WasColdStart=cold; await Activate(target); return target;
        }
    }
    internal static class ClientDiscovery
    {
        internal static ClientLaunchEntry Resolve(ClientProfile profile)
        {
            if(!string.IsNullOrWhiteSpace(profile.appUserModelId))return new ClientLaunchEntry { AppId=profile.appUserModelId };
            if(!string.IsNullOrWhiteSpace(profile.exePath) && File.Exists(profile.exePath))return new ClientLaunchEntry { Executable=profile.exePath };
            // Store apps use the stable AUMID, including when their process image
            // happens to expose a versioned WindowsApps path.
            if(profile.id=="codex_desktop") {
                var appId=FindAppId();if(appId!=null)return new ClientLaunchEntry { AppId=appId };
            }
            foreach(var window in ClientWindows.Find(profile)) if(!string.IsNullOrEmpty(window.Executable) && File.Exists(window.Executable) && window.Executable.IndexOf("WindowsApps",StringComparison.OrdinalIgnoreCase)<0)return new ClientLaunchEntry { Executable=window.Executable };
            string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach(string name in profile.processNames) {
                string path=Path.Combine(local,"Programs",name,name+".exe");if(File.Exists(path))return new ClientLaunchEntry { Executable=path };
            }
            foreach(RegistryHive hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine}) foreach(RegistryView view in new[]{RegistryView.Registry64,RegistryView.Registry32}) {
                using(var root=RegistryKey.OpenBaseKey(hive,view))using(var uninstall=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")) {
                    if(uninstall==null)continue;
                    foreach(string key in uninstall.GetSubKeyNames())using(var app=uninstall.OpenSubKey(key)) {
                        string label=app==null?null:app.GetValue("DisplayName") as string;
                        if(label==null || !profile.processNames.Any(n=>string.Equals(label,n,StringComparison.OrdinalIgnoreCase)))continue;
                        string location=app.GetValue("InstallLocation") as string;
                        foreach(string name in profile.processNames)if(!string.IsNullOrEmpty(location)) {
                            string path=Path.Combine(location,name+".exe");if(File.Exists(path))return new ClientLaunchEntry { Executable=path };
                        }
                    }
                }
            }
            var shortcut=FromShortcuts(profile);return shortcut ?? new ClientLaunchEntry();
        }
        private static string FindAppId()
        {
            // Local registered shell apps; no package-version assumptions or PowerShell subprocess.
            Type type=Type.GetTypeFromProgID("Shell.Application");if(type==null)return null;
            object shell=null,folder=null,items=null;
            try {
                shell=Activator.CreateInstance(type); folder=type.InvokeMember("NameSpace",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{"shell:AppsFolder"});
                items=folder.GetType().InvokeMember("Items",System.Reflection.BindingFlags.InvokeMethod,null,folder,null);
                foreach(object item in (System.Collections.IEnumerable)items)try {
                    string path=Convert.ToString(item.GetType().InvokeMember("Path",System.Reflection.BindingFlags.GetProperty,null,item,null));
                    if(System.Text.RegularExpressions.Regex.IsMatch(path ?? "",@"^OpenAI\.Codex_[A-Za-z0-9]+!App$"))return path;
                }finally{if(Marshal.IsComObject(item))Marshal.ReleaseComObject(item);}
            } catch(COMException) { }
            finally { foreach(object value in new[]{items,folder,shell}) if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value); }
            return null;
        }
        private static ClientLaunchEntry FromShortcuts(ClientProfile profile)
        {
            Type type=Type.GetTypeFromProgID("WScript.Shell");if(type==null)return null;object shell=Activator.CreateInstance(type);
            try {
                foreach(string root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)}) {
                    if(!Directory.Exists(root))continue;
                    foreach(string file in Directory.GetFiles(root,"*.lnk",SearchOption.AllDirectories)) {
                        if(!profile.processNames.Any(n=>string.Equals(Path.GetFileNameWithoutExtension(file),n,StringComparison.OrdinalIgnoreCase)))continue;
                        object link=type.InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{file});
                        try {
                            string path=Convert.ToString(link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null));
                            if(File.Exists(path) && profile.processNames.Contains(Path.GetFileNameWithoutExtension(path),StringComparer.OrdinalIgnoreCase))return new ClientLaunchEntry { Executable=path };
                        } finally { if(Marshal.IsComObject(link))Marshal.ReleaseComObject(link); }
                    }
                }
            } catch(COMException) { }
            finally { Marshal.ReleaseComObject(shell); }
            return null;
        }
    }

    internal interface IClientDeliverySession
    {
        Task Ready();
        bool ColdStart { get; }
        Task<bool> WaitForWorkspaceReady();
        Task<bool> WaitForCodexReady(bool emptyComposer);
        Task<bool> WaitForConversationReady();
        Task<bool> SelectNoProject(string label);
        Task ConfirmConversation(bool startupBlocked);
        Task Key(string key);
        Task<bool> FilterProjects(string text);
        Task<bool> OpenComposerProjectPicker();
        Task Wait(int milliseconds);
        Task<bool> SelectProject(string projectPath, string projectName);
        Task ConfirmProject(string projectPath, bool newChat, string projectName);
        Task NewChat();
        Task PasteBody(string text, string pasteKey, string sendKey, int delay);
    }
    internal static class ClientDelivery
    {
        internal static bool UsesZCodeComposer(ClientProfile profile)
        {
            // Existing saved defaults used Ctrl+O. Use the verified composer
            // picker for those too, while preserving explicit custom shortcuts.
            return profile.id=="zcode_desktop" && string.IsNullOrWhiteSpace(profile.openProjectKey) && (string.IsNullOrWhiteSpace(profile.openFolderKey) || profile.openFolderKey=="Ctrl+O");
        }

        internal static string NoProjectLabel(ClientProfile profile)
        {
            return profile.id == "antigravity_app" ? "不关联项目" : "不在项目中工作";
        }
        internal static void ValidateProject(string path)
        {
            if(string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || !Directory.Exists(path)) throw new ArgumentException("请选择存在的本地项目目录。");
        }
        internal static string ProjectName(string projectPath,string configuredName=null)
        {
            return string.IsNullOrWhiteSpace(configuredName)?Path.GetFileName(projectPath.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)):configuredName.Trim();
        }
        internal static async Task Run(IClientDeliverySession session, ClientProfile profile, string projectPath, string body, string pasteKey, bool send, string sendKey, int delay, string projectName=null)
        {
            bool hasProject = !string.IsNullOrWhiteSpace(projectPath);
            if (hasProject) { ValidateProject(projectPath); projectName = ProjectName(projectPath, projectName); }
            if(string.IsNullOrWhiteSpace(body) || Encoding.UTF8.GetByteCount(body)>1000000 || body.IndexOf('\0')>=0)throw new ArgumentException("待粘贴正文为空、超过 1 MB 或含有空字符。");
            await session.Ready();
            bool maySend=send;
            if (!hasProject)
            {
                if (!await session.WaitForWorkspaceReady())
                {
                    await session.ConfirmConversation(true); maySend = false;
                }
                else
                {
                    // New chat can inherit the active project even with an empty composer.
                    await session.NewChat();
                    if (!await session.WaitForConversationReady() ||
                        !await session.SelectNoProject(NoProjectLabel(profile)) ||
                        !await session.WaitForConversationReady())
                    {
                        await session.ConfirmConversation(false);
                        maySend = false;
                    }
                }
            }
            else if(session.ColdStart && !await session.WaitForWorkspaceReady()) {
                // Only an unrecognized or blocked startup needs manual handoff.
                // A positively identified workspace uses the normal project route.
                await session.ConfirmProject(projectPath,true,projectName);
                maySend=false;
            } else {
                if(!string.IsNullOrEmpty(profile.ensureModeKey)) { await session.Key(profile.ensureModeKey); await session.Wait(profile.afterShortcut); }
                if(profile.id=="codex_desktop" && !await session.WaitForCodexReady(false)) {
                    await session.ConfirmProject(projectPath,true,projectName);
                    maySend=false;
                } else {
                    bool automaticallySelected=await NavigateProject(session,profile,projectPath,projectName);
                    maySend=maySend && automaticallySelected;
                }
            }
            await session.Wait(profile.afterProjectSelect);
            if(!string.IsNullOrEmpty(profile.focusInputKey)) { await session.Key(profile.focusInputKey);await session.Wait(profile.afterShortcut); }
            await session.PasteBody(body,pasteKey,maySend?sendKey:null,delay);
        }
        // A project route retains a send request only after automatic selection.
        // Every manual handoff is paste-only, even after the user accepts it.
        private static async Task<bool> NavigateProject(IClientDeliverySession session,ClientProfile profile,string projectPath,string projectName)
        {
            if(UsesZCodeComposer(profile)) {
                await session.NewChat();
                bool opened=await session.OpenComposerProjectPicker();
                bool filtered=opened && await session.FilterProjects(projectName);
                bool selected=filtered && await session.SelectProject(projectPath,projectName);
                if(!selected)return await ConfirmForPaste(session,projectPath,false,projectName);
                return true;
            }
            // Codex's picker belongs to a fresh, ready composer.
            if(profile.id=="codex_desktop") {
                await session.NewChat();
                if(!await session.WaitForCodexReady(true))return await ConfirmForPaste(session,projectPath,false,projectName);
            }
            if(!string.IsNullOrEmpty(profile.openProjectKey)) {
                await session.Key(profile.openProjectKey);await session.Wait(profile.afterShortcut);
                bool filtered=await session.FilterProjects(projectName);
                bool selected=filtered && await session.SelectProject(projectPath,projectName);
                if(!selected)return await ConfirmForPaste(session,projectPath,!profile.projectSelectCreatesNewChat && profile.id!="codex_desktop",projectName);
                if(!profile.projectSelectCreatesNewChat && profile.id!="codex_desktop")await session.NewChat();
            } else {
                await session.Key(profile.openFolderKey);await session.Wait(profile.afterShortcut);
                bool selected=await session.SelectProject(projectPath,projectName);
                if(!selected)return await ConfirmForPaste(session,projectPath,true,projectName);
                await session.NewChat();
            }
            return true;
        }
        private static async Task<bool> ConfirmForPaste(IClientDeliverySession session,string projectPath,bool newChat,string projectName)
        {
            await session.ConfirmProject(projectPath,newChat,projectName);
            return false;
        }
        internal static async Task Deliver(Form owner, ClientProfile profile, string projectPath, string body, string pasteKey, bool send, string sendKey, int delay, string projectName=null,Action<string> progress=null)
        {
            var session=new NativeClientSession(owner,profile,progress);
            bool busy=AgentDelivery.BeginOutput();
            if(!busy)throw new InvalidOperationException("另一个投递正在进行。");
            try {
                Exception failure=null;
                try { await Run(session,profile,projectPath,body,pasteKey,send,sendKey,delay,projectName); }catch(Exception e){failure=e;}
                await session.DisposeClipboard();
                if(failure!=null)System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            } finally { AgentDelivery.EndOutput(); }
        }
    }
    internal sealed class ClientDeliveryTrace
    {
        private readonly string client;
        private readonly string path;
        private string stage="starting";
        private readonly bool sendRequested;
        private bool sendKeyIssued;
        internal ClientDeliveryTrace(string client, bool sendRequested)
        {this.client=client;this.sendRequested=sendRequested;path=Path.Combine(FlowProfile.DataDirectory,"client-delivery-last.json");Record(stage);}
        internal void Record(string next) {stage=next;if(next=="send-key-issued")sendKeyIssued=true;Write(null);}
        internal void Failed(Exception error) {Write(error.GetType().Name);}
        private void Write(string error)
        {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp=path+".tmp";
                File.WriteAllText(temp,new JavaScriptSerializer().Serialize(new {client=client,stage=stage,send_requested=sendRequested,send_key_issued=sendKeyIssued,error_type=error,updated_at_utc=DateTime.UtcNow.ToString("o")}),new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    internal sealed class NativeClientSession : IClientDeliverySession
    {
        private readonly Form owner;
        private readonly ClientProfile profile;
        private readonly Action<string> progress;
        private ClientWindow target;
        private ClipboardLease clipboard;
        private bool bodyMayHaveStarted;
        private AutomationElement projectMenu;
        private bool startupNeedsAttention;
        internal string ProjectPickerDiagnostic;
        internal string ProjectSearchDiagnostic;
        internal string WorkspaceDiagnostic;
        internal string WorkspaceEvidence;
        [StructLayout(LayoutKind.Explicit,Size=40)] private struct MOUSEINPUT
        {
            [FieldOffset(0)] internal uint Type;
            [FieldOffset(20)] internal uint Flags;
        }
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(AgentDelivery.POINT point);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr handle,uint flags);
        [DllImport("user32.dll",SetLastError=true)] private static extern uint SendInput(uint count,MOUSEINPUT[] inputs,int size);
        private static readonly string[] ProjectMenuNames={"选择项目","Choose workspace","ワークスペースを選択"};
        internal NativeClientSession(Form owner,ClientProfile profile,Action<string> progress=null) { this.owner=owner;this.profile=profile;this.progress=progress; }
        private void Report(string stage) {if(progress!=null)progress(stage);}
        public bool ColdStart { get { return target.WasColdStart; } }
        public async Task Ready() { Report("clipboard-capture");clipboard=await ClipboardLease.Capture(owner.Handle);Report("waiting-client-window");target=await ClientWindows.EnsureReady(owner,profile,ClientDiscovery.Resolve(profile));Report("client-window-activated"); }
        internal static bool IsWorkspaceAction(string name)
        {
            return new[]{"新建任务","新任务","新建会话","新对话","新建聊天","New task","New chat","New conversation"}.Any(v=>string.Equals(v,(name??"").Trim(),StringComparison.OrdinalIgnoreCase));
        }
        internal static bool IsStartupAction(string name)
        {
            return new[]{"登录","登陆","重新登录","Sign in","Log in","Sign in to ZCode","Sign in to Codex","Continue with Google","Continue with GitHub","使用 Google 登录","使用 GitHub 登录","立即更新","重启以更新","Update now","Restart to update","信任此项目","信任此工作区","Trust workspace","Trust this workspace"}.Any(v=>string.Equals(v,(name??"").Trim(),StringComparison.OrdinalIgnoreCase));
        }
        internal static bool IsCodexModeSwitch(string name,bool codexOnly)
        {
            string value=(name??"").Trim();
            string[] prefixes={"切换模式，当前模式：","切换模式,当前模式:","Switch mode, current mode:","Switch modes, current mode:"};
            foreach(string prefix in prefixes)if(value.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) {
                string mode=value.Substring(prefix.Length).Trim();
                return string.Equals(mode,"Codex",StringComparison.OrdinalIgnoreCase) || (!codexOnly && new[]{"ChatGPT","Atlas"}.Any(v=>string.Equals(v,mode,StringComparison.OrdinalIgnoreCase)));
            }
            return false;
        }
        // One outstanding read at a time. A stalled accessibility provider cannot
        // block the owner UI, cancellation checks, or the overall wait deadline.
        internal static async Task<int> WaitForUiState(Func<Task<int>> read,Action check,int timeout)
        {
            var timer=Stopwatch.StartNew();Task<int> pending=null;int stable=0;
            while(timer.ElapsedMilliseconds<timeout) {
                check();
                if(pending==null) {
                    pending=read();
                    ObserveRead(pending);
                }
                if(pending.IsCompleted) {
                    int state=await pending;pending=null;
                    if(state==2)return 2;
                    if(state==1){if(++stable>=2)return 1;}else stable=0;
                }
                await Task.Delay(100);
            }
            check();return 0;
        }
        private static void ObserveRead(Task pending)
        {pending.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);}
        private int ReadWorkspaceState(IntPtr handle,bool codexMode,bool emptyComposer)
        {
            try {
                var root=AutomationElement.FromHandle(handle);bool ready=false,modeReady=!codexMode;int emptyCount=0;
                foreach(AutomationElement element in root.FindAll(TreeScope.Descendants,Condition.TrueCondition)) {
                    var info=element.Current;if(info.IsOffscreen || !info.IsEnabled)continue;
                    if(info.IsPassword || (info.ControlType==ControlType.Button && IsStartupAction(info.Name)) || info.ControlType==ControlType.Window)return 2;
                    if(info.ControlType==ControlType.Button) {
                        if(IsWorkspaceAction(info.Name))ready=true;
                        if(profile.id=="codex_desktop" && IsCodexModeSwitch(info.Name,codexMode)){modeReady=true;if(!codexMode)ready=true;}
                    }
                    object value;
                    if(AgentDelivery.IsEditableType(info.ControlType) && AgentDelivery.IsComposerName(info.Name) && element.TryGetCurrentPattern(ValuePattern.Pattern,out value) && !((ValuePattern)value).Current.IsReadOnly) {
                        ready=true;if(string.IsNullOrWhiteSpace(((ValuePattern)value).Current.Value))emptyCount++;
                    }
                }
                WorkspaceEvidence="ready="+ready+"; mode="+modeReady+"; empty="+emptyCount;
                return ready && modeReady && (!emptyComposer || emptyCount==1)?1:0;
            }catch(ElementNotAvailableException){return 0;}catch(COMException){return 0;}
        }
        // Read-only polling: no shortcuts, clicks or clipboard writes until a
        // workspace control is present and no visible startup blocker is found.
        public async Task<bool> WaitForWorkspaceReady()
        {
            return await WaitForWorkspace(false,false);
        }
        public Task<bool> WaitForCodexReady(bool emptyComposer) {return WaitForWorkspace(true,emptyComposer);}
        public Task<bool> WaitForConversationReady() { return WaitForWorkspace(false, true); }
        internal static int WorkspaceTimeout(string client,bool coldStart)
        {
            // The Codex shell can appear well before its local workspace connects.
            return client=="codex_desktop" && coldStart?60000:20000;
        }
        private async Task<bool> WaitForWorkspace(bool codexMode,bool emptyComposer)
        {
            startupNeedsAttention=true;WorkspaceDiagnostic=emptyComposer?(codexMode?"等待 Codex 新草稿输入框":"等待普通会话输入框"):codexMode?"等待 Codex 模式就绪":"等待客户端界面加载";
            Report(emptyComposer?(codexMode?"waiting-codex-composer":"waiting-conversation-composer"):codexMode?"waiting-codex-mode":"waiting-workspace");
            IntPtr handle=target.Handle;
            int state=await WaitForUiState(()=>Task.Run(()=>ReadWorkspaceState(handle,codexMode,emptyComposer)),()=>{ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);},WorkspaceTimeout(profile.id,ColdStart));
            startupNeedsAttention=state!=1;
            WorkspaceDiagnostic=state==1?"客户端工作区已就绪":state==2?"客户端有登录、更新或弹窗需要处理":"等待客户端工作区就绪超时";
            if(state==0)WorkspaceDiagnostic+=" ("+WorkspaceEvidence+")";
            Report(state==1?"workspace-ready":state==2?"workspace-blocked":"workspace-timeout:"+WorkspaceEvidence);
            return state==1;
        }
        public async Task Wait(int milliseconds) { await ClientWindows.Pause(owner,milliseconds); }
        public async Task Key(string key) { Report("navigation:"+key);AgentDelivery.EnsureNotCancelled(owner); ClientWindows.Check(target); await AgentDelivery.SendNavigation(owner,key,delegate{ClientWindows.Check(target);}); }
        public async Task Paste(string text)
        {
            ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);
            if(clipboard==null)clipboard=await ClipboardLease.Capture(owner.Handle);await clipboard.WriteNext(text);
            await Wait(150);await clipboard.VerifyReplacement();await Key("Ctrl+V");await Wait(500);
        }
        public Task<bool> OpenComposerProjectPicker() { return OpenComposerProjectPicker(true); }
        private async Task<bool> OpenComposerProjectPicker(bool focusSearch)
        {
            ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);projectMenu=null;ProjectPickerDiagnostic="trigger";
            try {
                var root=AutomationElement.FromHandle(target.Handle);
                var buttons=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button));
                var triggers=buttons.Cast<AutomationElement>().Where(e=>!e.Current.IsOffscreen && e.Current.IsEnabled && ProjectMenuNames.Contains(e.Current.Name)).ToList();
                if(triggers.Count!=1){ProjectPickerDiagnostic="trigger count "+triggers.Count;return false;}
                object pattern;ClientWindows.Check(target);
                if(triggers[0].TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out pattern)) {
                    var expand=(ExpandCollapsePattern)pattern;
                    if(expand.Current.ExpandCollapseState!=ExpandCollapseState.Expanded)expand.Expand();
                }
                else if(triggers[0].TryGetCurrentPattern(InvokePattern.Pattern,out pattern))((InvokePattern)pattern).Invoke();
                else return false;
                ProjectPickerDiagnostic="menu";
                await Wait(profile.afterShortcut);ClientWindows.Check(target);
                var menus=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Menu)).Cast<AutomationElement>().Where(e=>!e.Current.IsOffscreen && ProjectMenuNames.Contains(e.Current.Name)).ToList();
                if(menus.Count!=1)return false;
                if (!focusSearch) { projectMenu=menus[0]; return true; }
                ProjectPickerDiagnostic="search";
                var edits=menus[0].FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit)).Cast<AutomationElement>().Where(e=>!e.Current.IsOffscreen && e.Current.IsEnabled && !e.Current.IsPassword).ToList();
                if(edits.Count!=1 || !edits[0].TryGetCurrentPattern(ValuePattern.Pattern,out pattern) || ((ValuePattern)pattern).Current.IsReadOnly)return false;
                ProjectPickerDiagnostic="search focus";
                edits[0].SetFocus();await Wait(150);ClientWindows.Check(target);
                if(!await ClickEditor(edits[0]))return false;
                projectMenu=menus[0];ProjectPickerDiagnostic="ready";return true;
            }catch(ElementNotAvailableException e){ProjectPickerDiagnostic+=": "+e.Message;return false;}catch(COMException e){ProjectPickerDiagnostic+=": "+e.Message;return false;}catch(InvalidOperationException e){ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);ProjectPickerDiagnostic+=": "+e.Message;return false;}
        }
        private static List<AutomationElement> NoProjectOptions(AutomationElement scope, string label, bool includeOffscreen = false)
        {
            // Only inspect the fixed actions in the unfiltered picker. These are not project search results.
            Condition names = new PropertyCondition(AutomationElement.NameProperty, label);
            if (label == "不关联项目")
                names = new OrCondition(names, new PropertyCondition(AutomationElement.NameProperty, "未关联项目"));
            return scope.FindAll(TreeScope.Descendants, names).Cast<AutomationElement>().Where(e => {
                var info = e.Current;
                var type = info.ControlType;
                return (includeOffscreen || !info.IsOffscreen) && (type == ControlType.ListItem || type == ControlType.MenuItem ||
                    type == ControlType.CheckBox || type == ControlType.Button || type == ControlType.RadioButton);
            }).ToList();
        }
        private async Task<bool> ClearRetainedProjectFilter(AutomationElement scope, bool menu)
        {
            var edits = scope.FindAll(TreeScope.Descendants, new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox)))
                .Cast<AutomationElement>().Where(e => {
                    var info = e.Current;
                    if (info.IsOffscreen || !info.IsEnabled || info.IsPassword) return false;
                    string name = (info.Name ?? "").ToLowerInvariant();
                    return (menu || name.Contains("项目") || name.Contains("project")) &&
                        (name.Contains("搜索") || name.Contains("search") || name.Contains("筛选") || name.Contains("filter"));
                }).ToList();
            object pattern;
            if (edits.Count != 1 || !edits[0].TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return false;
            var filter = (ValuePattern)pattern;
            if (filter.Current.IsReadOnly || string.IsNullOrEmpty(filter.Current.Value)) return false;
            ClientWindows.Check(target);
            AgentDelivery.EnsureNotCancelled(owner);
            filter.SetValue(string.Empty);
            await Wait(profile.afterShortcut);
            ClientWindows.Check(target);
            return string.IsNullOrEmpty(filter.Current.Value);
        }
        public async Task<bool> SelectNoProject(string label)
        {
            Report("clearing-inherited-project");
            ClientWindows.Check(target);
            AgentDelivery.EnsureNotCancelled(owner);
            try {
                var root = AutomationElement.FromHandle(target.Handle);
                bool menu = ClientDelivery.UsesZCodeComposer(profile);
                AutomationElement scope;
                if (menu) {
                    if (!await OpenComposerProjectPicker(false)) return false;
                    scope = projectMenu;
                } else {
                    if (string.IsNullOrWhiteSpace(profile.openProjectKey)) return false;
                    // Codex can show the same caption on the composer and in the popup.
                    bool existingCaption = NoProjectOptions(root, label).Count != 0;
                    await Key(profile.openProjectKey);
                    await Wait(profile.afterShortcut);
                    scope = null;
                    var opening = Stopwatch.StartNew();
                    do {
                        ClientWindows.Check(target);
                        var focused = AutomationElement.FocusedElement;
                        if (focused != null && focused.Current.ProcessId == (int)target.Pid)
                            scope = ProjectPopup(focused);
                        if (scope != null) break;
                        await Wait(120);
                    } while (opening.ElapsedMilliseconds < 1200);
                    if (scope == null && existingCaption) return false;
                    if (scope == null) scope = root;
                }
                ClientWindows.Check(target);
                bool popup = scope != root;
                var popupId = popup ? scope.GetRuntimeId() : null;
                var options = NoProjectOptions(scope, label, popup);
                if (options.Count == 0 && popup && await ClearRetainedProjectFilter(scope, menu))
                    options = NoProjectOptions(scope, label, true);
                var timer = Stopwatch.StartNew();
                while (options.Count == 0 && timer.ElapsedMilliseconds < 1500) {
                    await Wait(120);
                    ClientWindows.Check(target);
                    options = NoProjectOptions(scope, label, popup);
                }
                if (options.Count != 1 || !options[0].Current.IsEnabled) return false;
                var option = options[0];
                object pattern;
                if (option.Current.IsOffscreen) {
                    if (!option.TryGetCurrentPattern(ScrollItemPattern.Pattern, out pattern)) return false;
                    ClientWindows.Check(target);
                    AgentDelivery.EnsureNotCancelled(owner);
                    ((ScrollItemPattern)pattern).ScrollIntoView();
                    for (int i = 0; i < 10 && option.Current.IsOffscreen; i++) await Wait(100);
                    if (option.Current.IsOffscreen || !option.Current.IsEnabled) return false;
                }
                ClientWindows.Check(target);
                AgentDelivery.EnsureNotCancelled(owner);
                if (option.TryGetCurrentPattern(TogglePattern.Pattern, out pattern)) {
                    var toggle = (TogglePattern)pattern;
                    if (toggle.Current.ToggleState == ToggleState.On) await Key("Esc");
                    else if (toggle.Current.ToggleState == ToggleState.Off) toggle.Toggle();
                    else return false;
                } else if (option.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) {
                    ((InvokePattern)pattern).Invoke();
                } else if (option.TryGetCurrentPattern(SelectionItemPattern.Pattern, out pattern)) {
                    // A highlighted list row may only be the keyboard cursor, not a committed choice.
                    ((SelectionItemPattern)pattern).Select();
                    await Wait(150);
                    ClientWindows.Check(target);
                    var remaining = NoProjectOptions(scope, label);
                    if (remaining.Count != 0) {
                        if (remaining.Count != 1 || !Automation.Compare(remaining[0], option)) return false;
                        option.SetFocus();
                        if (!Automation.Compare(AutomationElement.FocusedElement, option)) return false;
                        await Key("Enter");
                    }
                } else return false;
                await Wait(profile.afterProjectSelect);
                ClientWindows.Check(target);
                if (popup) {
                    // Check the original popup, not the newly updated composer button.
                    var kind = menu ? ControlType.Menu : ControlType.Window;
                    var open = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, kind));
                    if (open.Cast<AutomationElement>().Any(e => !e.Current.IsOffscreen && e.GetRuntimeId().SequenceEqual(popupId))) return false;
                } else if (NoProjectOptions(root, label).Count != 0) return false;
                if (menu && root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Menu))
                    .Cast<AutomationElement>().Any(e => !e.Current.IsOffscreen && ProjectMenuNames.Contains(e.Current.Name))) return false;
                projectMenu = null;
                Report("no-project-selected");
                return true;
            } catch (ElementNotAvailableException) { return false; }
            catch (COMException) { return false; }
            catch (InvalidOperationException) { ClientWindows.Check(target); AgentDelivery.EnsureNotCancelled(owner); return false; }
        }
        public async Task<bool> FilterProjects(string text)
        {
            Report("filtering-projects");
            ClientWindows.Check(target);ProjectSearchDiagnostic="focused search";
            try {
                var element=AutomationElement.FocusedElement;
                if(!ClientDelivery.UsesZCodeComposer(profile) && !IsProjectSearch(element)) {
                    // Some clients initially focus the first result rather than
                    // their search input. Locate one positively named input.
                    var root=AutomationElement.FromHandle(target.Handle);
                    var inputs=root.FindAll(TreeScope.Descendants,new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox))).Cast<AutomationElement>().Where(IsProjectSearch).ToList();
                    if(inputs.Count!=1){ProjectSearchDiagnostic="named search count: "+inputs.Count;return false;}
                    element=inputs[0];element.SetFocus();await Wait(150);
                    if(!await ClickEditor(element)){ProjectSearchDiagnostic="search click/focus not confirmed";return false;}
                }
                ProjectSearchDiagnostic="search validation";
                if(element==null || (!ClientDelivery.UsesZCodeComposer(profile) && element.Current.ProcessId!=(int)target.Pid) || element.Current.IsPassword || !AgentDelivery.IsEditableType(element.Current.ControlType))return false;
                string name=(element.Current.Name??"").ToLowerInvariant();
                if(!new[]{"search","filter","搜索","查找","筛选","项目选择"}.Any(v=>name.Contains(v)))return false;
                object pattern;if(!element.TryGetCurrentPattern(ValuePattern.Pattern,out pattern) || ((ValuePattern)pattern).Current.IsReadOnly)return false;
                if(ClientDelivery.UsesZCodeComposer(profile)) {
                    if(projectMenu==null || !projectMenu.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit)).Cast<AutomationElement>().Any(e=>Automation.Compare(e,element)))return false;
                    // This is the search inside the positively identified project
                    // menu. ZCode retains its last query across new drafts.
                    if(!string.IsNullOrEmpty(((ValuePattern)pattern).Current.Value)) {
                        await Key("Ctrl+A");if(!Automation.Compare(AutomationElement.FocusedElement,element))return false;
                    }
                } else if(!string.IsNullOrWhiteSpace(((ValuePattern)pattern).Current.Value))return false;
                await Paste(text);
                bool matched=string.Equals(((ValuePattern)element.GetCurrentPattern(ValuePattern.Pattern)).Current.Value,text,StringComparison.Ordinal);
                ProjectSearchDiagnostic=matched?"search readback matched":"search readback mismatch";return matched;
            }catch(ElementNotAvailableException){return false;}catch(COMException){return false;}
        }
        private bool IsProjectSearch(AutomationElement element)
        {
            if(element==null || element.Current.IsOffscreen || !element.Current.IsEnabled || element.Current.IsPassword || element.Current.ProcessId!=(int)target.Pid || !AgentDelivery.IsEditableType(element.Current.ControlType))return false;
            string name=(element.Current.Name??"").ToLowerInvariant();
            if(!new[]{"search","filter","搜索","查找","筛选","项目选择"}.Any(v=>name.Contains(v)))return false;
            object value;return element.TryGetCurrentPattern(ValuePattern.Pattern,out value) && !((ValuePattern)value).Current.IsReadOnly && string.IsNullOrWhiteSpace(((ValuePattern)value).Current.Value);
        }
        internal static bool ExactPath(string text,string path)
        {
            if(string.IsNullOrWhiteSpace(text))return false;
            return System.Text.RegularExpressions.Regex.IsMatch(text,@"(?:^|[\s""'(])"+System.Text.RegularExpressions.Regex.Escape(path)+@"(?=$|[\s""')])",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        internal static bool ProjectNameMatches(string label,string projectName)
        {
            if(string.IsNullOrWhiteSpace(label) || string.IsNullOrWhiteSpace(projectName))return false;
            string title=label.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(line=>line.Trim()).FirstOrDefault(line=>line.Length>0);
            return title!=null && string.Equals(title.Normalize(NormalizationForm.FormC),projectName.Trim().Normalize(NormalizationForm.FormC),StringComparison.OrdinalIgnoreCase);
        }
        internal static int UniqueProjectIndex(IList<string> labels,string projectName)
        {
            int selected=-1;
            for(int i=0;i<labels.Count;i++)if(ProjectNameMatches(labels[i],projectName)) {if(selected>=0)return -1;selected=i;}
            return selected;
        }
        public async Task<bool> SelectProject(string projectPath,string projectName)
        {
            Report("selecting-project");
            if(ClientDelivery.UsesZCodeComposer(profile))return await SelectComposerProject(projectName);
            // UIA is only used as positive evidence. An absent/lazy tree never
            // authorizes an Enter press into an unknown surface.
            if(!string.IsNullOrEmpty(profile.openFolderKey))return await TryFolder(projectPath);
            ClientWindows.Check(target);
            AutomationElement selected=null;object selectedPattern=null;
            try {
                var root=AutomationElement.FromHandle(target.Handle);
                var candidates=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem));
                var visible=new List<AutomationElement>();var labels=new List<string>();
                foreach(AutomationElement item in candidates)if(!item.Current.IsOffscreen) {visible.Add(item);labels.Add(item.Current.Name);}
                int index=UniqueProjectIndex(labels,projectName);
                if(index<0)return false;
                selected=visible[index];
                if(!selected.TryGetCurrentPattern(InvokePattern.Pattern,out selectedPattern) && !selected.TryGetCurrentPattern(SelectionItemPattern.Pattern,out selectedPattern))return false;
            } catch(ElementNotAvailableException) { return false; } catch(COMException) { return false; } catch(InvalidOperationException) { return false; }
            ClientWindows.Check(target);
            if(selectedPattern is InvokePattern)((InvokePattern)selectedPattern).Invoke();
            else {((SelectionItemPattern)selectedPattern).Select();selected.SetFocus();await Wait(150);await Key("Enter");}
            return true;
        }
        private async Task<bool> SelectComposerProject(string projectName)
        {
            ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);
            try {
                if(projectMenu==null || projectMenu.Current.IsOffscreen)return false;
                // ZCode exposes project menu choices as checkboxes. Restrict the
                // search to this menu; task rows and menu actions are unrelated.
                var items=projectMenu.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox)).Cast<AutomationElement>().ToList();
                int index=UniqueProjectIndex(items.Select(e=>e.Current.Name).ToList(),projectName);
                if(index<0)return false;
                var selected=items[index];
                if(new[]{"不在项目中工作","Work outside a project","プロジェクト外で作業"}.Contains(selected.Current.Name) || !selected.Current.IsEnabled)return false;
                object pattern;if(!selected.TryGetCurrentPattern(TogglePattern.Pattern,out pattern))return false;
                var toggle=(TogglePattern)pattern;
                if(selected.Current.IsOffscreen) {
                    if(!selected.TryGetCurrentPattern(ScrollItemPattern.Pattern,out pattern))return false;
                    ((ScrollItemPattern)pattern).ScrollIntoView();
                }
                if(selected.Current.IsOffscreen)return false;
                ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);toggle.Toggle();
                await Wait(profile.afterShortcut);ClientWindows.Check(target);
                var root=AutomationElement.FromHandle(target.Handle);
                if(root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Menu)).Cast<AutomationElement>().Any(e=>!e.Current.IsOffscreen && ProjectMenuNames.Contains(e.Current.Name)))return false;
                projectMenu=null;return true;
            }catch(ElementNotAvailableException){return false;}catch(COMException){return false;}catch(InvalidOperationException){ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);return false;}
        }
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle,out uint pid);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr handle,StringBuilder value,int length);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr handle,uint command);
        private async Task<bool> TryFolder(string path)
        {
            IntPtr foreground=AgentDelivery.GetForegroundWindow();uint pid;GetWindowThreadProcessId(foreground,out pid);
            var cls=new StringBuilder(100);GetClassName(foreground,cls,cls.Capacity);
            if(pid!=target.Pid)throw new InvalidOperationException("焦点已离开指定客户端，已停止操作。");
            if(foreground==target.Handle || cls.ToString()!="#32770" || GetWindow(foreground,4)!=target.Handle)return false;
            var original=target;target=new ClientWindow {Handle=foreground,Pid=pid,WasColdStart=original.WasColdStart};
            try {
                await Key("Ctrl+L");await Wait(200);
                var focused=AutomationElement.FocusedElement;
                if(focused==null || focused.Current.ProcessId!=(int)pid || focused.Current.ControlType!=ControlType.Edit || focused.Current.IsPassword)return false;
                await Paste(path);await Key("Enter");await Wait(profile.afterProjectSelect);
                var root=AutomationElement.FromHandle(foreground);
                var edits=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox));
                bool address=false;
                foreach(AutomationElement item in edits)if(ExactPath(item.Current.Name,path))address=true;
                if(!address)return false;
                var button=root.FindFirst(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.AutomationIdProperty,"1")));
                if(button==null || !(button.Current.Name=="选择文件夹" || button.Current.Name=="Select Folder" || button.Current.Name=="选择目录"))return false;
                ClientWindows.Check(target);button.SetFocus();await Key("Enter");await Wait(profile.afterProjectSelect);
                ClientWindows.Check(original);return true;
            } catch(ElementNotAvailableException){return false;}catch(COMException){return false;}
            finally {target=original;}
        }
        public async Task ConfirmProject(string projectPath,bool newChat,string projectName)
        {
            Report("confirming-project"+(ProjectSearchDiagnostic==null?"":":"+ProjectSearchDiagnostic));
            using(var confirmation=new ProjectHandoff(profile.displayName,projectPath,startupNeedsAttention,projectName,profile.openProjectKey)) {
                if(await InlinePages.ShowAsync(owner,confirmation)!=DialogResult.OK)throw new HandoffCancelled();
            }
            await ClientWindows.Activate(target);
            if(newChat)await NewChat();
        }
        public async Task ConfirmConversation(bool startupBlocked)
        {
            Report("confirming-conversation");
            using (var confirmation = new ConversationHandoff(profile.displayName, startupBlocked, ClientDelivery.NoProjectLabel(profile), profile.openProjectKey, WorkspaceDiagnostic))
                if (await InlinePages.ShowAsync(owner, confirmation) != DialogResult.OK) throw new HandoffCancelled();
            await ClientWindows.Activate(target);
        }
        public async Task NewChat() { await Key(profile.newChatKey);await Wait(profile.afterProjectSelect); }
        private async Task<bool> ClickEditor(AutomationElement editor)
        {
            System.Windows.Point location;
            if(!editor.TryGetClickablePoint(out location) || !Automation.Compare(AutomationElement.FromPoint(location),editor))return false;
            var point=new AgentDelivery.POINT {X=(int)location.X,Y=(int)location.Y};
            ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);
            if(GetAncestor(WindowFromPoint(point),2)!=target.Handle)return false;
            AgentDelivery.POINT previous;AgentDelivery.GetCursorPos(out previous);
            if(!SetCursorPos(point.X,point.Y))return false;
            Action restore=delegate {
                AgentDelivery.POINT current;AgentDelivery.GetCursorPos(out current);
                if(current.X==point.X && current.Y==point.Y)SetCursorPos(previous.X,previous.Y);
            };
            try {
                ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);
                if(GetAncestor(WindowFromPoint(point),2)!=target.Handle){restore();return false;}
                var click=new[]{new MOUSEINPUT {Flags=2},new MOUSEINPUT {Flags=4}};
                if(SendInput(2,click,40)!=2) {
                    SendInput(1,new[]{new MOUSEINPUT {Flags=4}},40);
                    throw new InvalidOperationException("Windows 未完整接受正文框点击，已停止投递。");
                }
                await Wait(150);ClientWindows.Check(target);
            }catch {restore();throw;}
            restore();var focused=AutomationElement.FocusedElement;
            return (Automation.Compare(focused,editor) && editor.Current.HasKeyboardFocus) || IsProjectPopupFocus(editor,focused);
        }
        private AutomationElement ProjectPopup(AutomationElement element)
        {
            var walker=TreeWalker.ControlViewWalker;
            for(int depth=0;element!=null && depth<20;depth++,element=walker.GetParent(element)) {
                if(element.Current.ControlType==ControlType.Window && element.Current.NativeWindowHandle!=target.Handle.ToInt64())return element;
                if(element.Current.NativeWindowHandle==target.Handle.ToInt64())break;
            }
            return null;
        }
        private bool IsProjectPopupFocus(AutomationElement search,AutomationElement focused)
        {
            // Editable ARIA comboboxes can report their active result as UIA
            // focus. Accept that only for a named project search and a result
            // inside the same separate popup, never for a message composer.
            if(search.Current.ControlType!=ControlType.ComboBox || !IsProjectSearch(search) || focused==null || focused.Current.ControlType!=ControlType.ListItem || focused.Current.ProcessId!=(int)target.Pid)return false;
            var popup=ProjectPopup(search);var resultPopup=ProjectPopup(focused);
            return popup!=null && resultPopup!=null && Automation.Compare(popup,resultPopup);
        }
        internal async Task<bool> FocusComposerInput()
        {
            ClientWindows.Check(target);AgentDelivery.EnsureNotCancelled(owner);
            try {
                var root=AutomationElement.FromHandle(target.Handle);
                // Do not move into the body while a project menu is still open.
                if(root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Menu)).Cast<AutomationElement>().Any(e=>!e.Current.IsOffscreen))return false;
                var editors=root.FindAll(TreeScope.Descendants,new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Edit),new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ComboBox))).Cast<AutomationElement>().Where(e=> {
                    if(e.Current.IsOffscreen || !e.Current.IsEnabled || e.Current.IsPassword)return false;
                    if(!AgentDelivery.IsComposerName(e.Current.Name))return false;
                    object value;return e.TryGetCurrentPattern(ValuePattern.Pattern,out value) && !((ValuePattern)value).Current.IsReadOnly && string.IsNullOrWhiteSpace(((ValuePattern)value).Current.Value);
                }).ToList();
                if(editors.Count!=1)return false;
                editors[0].SetFocus();await Wait(150);ClientWindows.Check(target);
                return await ClickEditor(editors[0]);
            }catch(ElementNotAvailableException){return false;}catch(COMException){return false;}
        }
        public async Task PasteBody(string text,string pasteKey,string sendKey,int delay)
        {
            Report("locating-composer");
            // Keep the original clipboard across project and body pastes.
            ClientWindows.Check(target);
            bool knownComposer=ClientDelivery.UsesZCodeComposer(profile)?await FocusComposerInput():(string.IsNullOrEmpty(profile.focusInputKey)?AgentDelivery.HasNamedComposerFocus(target.Handle):AgentDelivery.HasEditableFocus(target.Handle));
            if(!knownComposer)knownComposer=await FocusComposerInput();
            if(knownComposer) {
                Report("pasting-body");
                await AgentDelivery.PasteWithLease(owner,text,pasteKey,sendKey,delay,target.Handle,target.Pid,clipboard,delegate(ClipboardLease value){clipboard=value;},delegate{bodyMayHaveStarted=true;});
            } else {
                Report("waiting-manual-composer");
                // When a client exposes no reliable composer focus, the user
                // explicitly picks its input. Reject every other application's window.
                await AgentDelivery.PickAndPasteForClient(owner,text,pasteKey,sendKey,delay,target.Handle,target.Pid,clipboard,delegate(ClipboardLease value){clipboard=value;},delegate{bodyMayHaveStarted=true;});
            }
            Report(sendKey == null ? "body-pasted" : "send-key-issued");
        }
        internal async Task DisposeClipboard()
        {
            if(clipboard==null)return;
            string error=await clipboard.Restore();clipboard=null;
            if(error!=null)throw new DeliveryException(error,bodyMayHaveStarted);
        }
    }

    internal sealed class HandoffCancelled : InvalidOperationException
    {
        internal HandoffCancelled() : base("已取消，填写内容已保留。") {}
    }

    internal class DeliveryNotice : Form
    {
        private static int P(int n) { return FlowTheme.P(n); }
        private readonly string client, heading, hint;
        private readonly bool failure;
        internal readonly Size CardSize;

        internal DeliveryNotice(string client, string heading, string body, string hint, string action = null)
        {
            this.client = client;
            this.heading = heading;
            this.hint = hint;
            failure = action == null;
            Text = "FlowLaunch · 启流 · " + heading;
            AccessibleName = heading + " " + client;
            AutoScaleMode = AutoScaleMode.None;
            Font = FlowTheme.Font(10);
            BackColor = FlowTheme.Panel;
            ForeColor = FlowTheme.Ink;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            DoubleBuffered = true;
            int width = P(590), textWidth = width - P(84);
            int lines = TextRenderer.MeasureText(body, Font, new Size(textWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl).Height;
            int height = Math.Max(P(72), Math.Min(P(198), lines + P(30)));
            CardSize = ClientSize = new Size(width, P(186) + height);
            var message = new Label { Text = body, UseMnemonic = false, BackColor = FlowTheme.Preview,
                ForeColor = FlowTheme.Ink, TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(P(42), P(75), textWidth, height) };
            if (lines > height - P(16) || body.Split(' ', '\n').Any(word => TextRenderer.MeasureText(word, Font).Width > textWidth)) {
                var details = new TextBox { Text = body, Multiline = true, ReadOnly = true, WordWrap = true,
                    BorderStyle = BorderStyle.None, ForeColor = FlowTheme.Ink, BackColor = FlowTheme.Preview,
                    ScrollBars = ScrollBars.Vertical, Bounds = new Rectangle(P(42), P(86), textWidth, height-P(22)) };
                Controls.Add(details);
            } else Controls.Add(message);
            var cancel = new FlowButton(failure ? "返回填写" : "取消") {
                DialogResult = DialogResult.Cancel, Primary = failure, Outline = !failure,
                Bounds = new Rectangle(width-P(failure ? 144 : 322), ClientSize.Height-P(60), P(failure ? 118 : 94), P(36)) };
            Controls.Add(cancel);
            CancelButton = cancel;
            if (!failure) Controls.Add(new FlowButton(action) { Primary = true, DialogResult = DialogResult.OK,
                Bounds = new Rectangle(width-P(216), ClientSize.Height-P(60), P(190), P(36)) });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var accent = failure ? FlowTheme.Danger : FlowTheme.GoldLight;
            using (var pen = new Pen(FlowTheme.InputBorder))
            using (var edge = FlowTheme.Round(new RectangleF(0,0,Width-1,Height-1),P(12))) g.DrawPath(pen, edge);
            using (var fill = new SolidBrush(failure ? Color.FromArgb(255,237,235) : FlowTheme.Hover))
                g.FillEllipse(fill, P(26), P(20), P(36), P(36));
            using (var bold = FlowTheme.Font(13,FontStyle.Bold)) {
                FlowTheme.Text(g, failure ? "!" : "↗", bold, accent, new Rectangle(P(26),P(19),P(36),P(36)), ContentAlignment.MiddleCenter);
                FlowTheme.Text(g, heading, bold, FlowTheme.Ink, new Rectangle(P(74),P(17),Width-P(250),P(42)),ContentAlignment.MiddleLeft);
            }
            FlowTheme.Text(g,client,Font,FlowTheme.Secondary,new Rectangle(Width-P(172),P(18),P(146),P(40)),ContentAlignment.MiddleRight);
            using (var fill = new SolidBrush(FlowTheme.Preview))
            using (var area = FlowTheme.Round(new RectangleF(P(26),P(75),Width-P(52),Height-P(186)),P(7))) g.FillPath(fill, area);
            using (var small = FlowTheme.Font(9))
                FlowTheme.Text(g,hint,small,FlowTheme.Secondary,new Rectangle(P(26),Height-P(108),Width-P(52),P(36)),ContentAlignment.MiddleLeft);
        }
    }

    internal sealed class ConversationHandoff : DeliveryNotice
    {
        internal ConversationHandoff(string client, bool startupBlocked, string labelText, string key = null, string diagnostic = null)
            : base(client, startupBlocked ? "请先完成客户端启动" : "请确认普通会话",
                (startupBlocked ? "处理登录或更新提示，再新建聊天。" :
                    diagnostic != null && diagnostic != "客户端工作区已就绪" ? "未能确认空白输入框，请检查新聊天。" : "未能确认新聊天已解除项目关联。") +
                "\r\n\r\n打开项目列表" + (string.IsNullOrEmpty(key) ? "" : "（" + key + "）") + "，直接选择" +
                (labelText == "不关联项目" ? "“未关联项目”或“不关联项目”。" : "“" + labelText + "”。"),
                "确认输入框为空后继续。本次仅粘贴，不会自动发送。", "会话已建好，仅粘贴") {}
    }

    internal sealed class ProjectHandoff : DeliveryNotice
    {
        internal ProjectHandoff(string client,string path,bool cold,string projectName=null,string key=null)
            : base(client,cold ? "请先完成客户端启动" : "请手动选择项目",
                (cold ? "处理登录或更新提示，再打开目标项目。" : "请在项目列表" + (string.IsNullOrEmpty(key) ? "" : "（" + key + "）") + "中选择以下项目。") +
                "\r\n\r\n项目：" + ClientDelivery.ProjectName(path,projectName) + "\r\n目录：" + path + "\r\n本次仅粘贴，不会自动发送。",
                "请核对项目名称和目录，确认后继续。","项目已选好，仅粘贴") {}
    }

    internal sealed class DeliveryProject
    {
        internal string Name,Path;
        public override string ToString() { return Name; }
    }
    internal sealed class ClientSettingsDialog : Form
    {
        private readonly List<ClientProfile> profiles;
        private readonly FlowSelect client=new FlowSelect();
        private readonly Dictionary<string,TextBox> fields=new Dictionary<string,TextBox>();
        private ClientProfile selected;
        internal ClientSettingsDialog(List<ClientProfile> profiles)
        {
            this.profiles=profiles;Text="FlowLaunch · 启流 · 客户端设置";AccessibleName=Text;FlowTheme.DarkWindow(this);BackColor=FlowTheme.Background;ForeColor=FlowTheme.Ink;Font=FlowTheme.Font(10);
            Size=new Size(FlowTheme.P(760),FlowTheme.P(720));MinimumSize=new Size(FlowTheme.P(640),FlowTheme.P(580));StartPosition=FormStartPosition.CenterParent;TopMost=false;
            var layout=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=2,RowCount=4 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,70));layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute,46));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,50));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,58));Controls.Add(layout);
            client.Dock=DockStyle.Fill;client.AccessibleName="配置的客户端";client.Items.AddRange(profiles.Cast<object>().ToArray());layout.Controls.Add(client,0,0);
            var discover=new FlowButton("自动发现启动入口") { Dock=DockStyle.Fill,Outline=true };layout.Controls.Add(discover,1,0);
            var description=new Label { Text="ZCode 默认从新任务页打开项目菜单；项目入口键可留空。其他默认键已核实，可按实际绑定覆盖。启动入口可自动发现。",Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft };layout.Controls.Add(description,0,1);layout.SetColumnSpan(description,2);
            var scroll=new Panel { AutoScroll=true,Dock=DockStyle.Fill };layout.Controls.Add(scroll,0,2);layout.SetColumnSpan(scroll,2);
            var table=new TableLayoutPanel { AutoSize=true,Dock=DockStyle.Top,ColumnCount=2,Padding=new Padding(0,0,12,0) };table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,FlowTheme.P(155)));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));scroll.Controls.Add(table);
            foreach(var pair in new[]{new[]{"exePath","启动 EXE"},new[]{"appUserModelId","应用标识 AUMID"},new[]{"ensureModeKey","切换模式"},new[]{"openProjectKey","项目选择器"},new[]{"openFolderKey","打开工作区"},new[]{"newChatKey","新建会话"},new[]{"focusInputKey","聚焦输入框"},new[]{"sendKey","默认发送键"},new[]{"coldStartExtra","冷启动等待 · ms"},new[]{"afterShortcut","快捷键后等待 · ms"},new[]{"afterProjectSelect","项目切换等待 · ms"}}) {
                int row=table.RowCount++;table.RowStyles.Add(new RowStyle(SizeType.Absolute,FlowTheme.P(44)));
                table.Controls.Add(new Label { Text=pair[1],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft },0,row);
                var text=new TextBox { AccessibleName=pair[1] };var frame=new FlowInput(text) { Dock=DockStyle.Fill,Margin=new Padding(2,3,2,3) };table.Controls.Add(frame,1,row);fields[pair[0]]=text;
            }
            var footer=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(0,12,0,0) };layout.Controls.Add(footer,0,3);layout.SetColumnSpan(footer,2);
            var save=new FlowButton("保存") { Primary=true,Size=new Size(FlowTheme.P(100),FlowTheme.P(36)) };
            var cancel=new FlowButton("取消") { DialogResult=DialogResult.Cancel,Size=save.Size };footer.Controls.Add(save);footer.Controls.Add(cancel);CancelButton=cancel;
            var adapt=new FlowButton("适配其他 Agent") { Outline=true,Size=new Size(FlowTheme.P(154),FlowTheme.P(36)) };footer.Controls.Add(adapt);
            adapt.Click+=delegate {try {
                var guide=new PreviewEditor(File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AGENT-ADAPTER-GUIDE.md")),0,"适配其他 Agent","适配指南 · 在当前页面阅读");
                guide.SetReadOnly();InlinePages.Show(this,guide);
            }catch(Exception e){description.Text=e.Message;description.ForeColor=FlowTheme.Danger;}};
            client.SelectedIndexChanged+=delegate { try { CaptureDraft();ShowSelected(); }catch(Exception e){description.Text=e.Message;description.ForeColor=FlowTheme.Danger;} };
            discover.Click+=delegate { try { CaptureDraft();var found=ClientDiscovery.Resolve(selected);if(!found.Available)throw new IOException(found.Description);fields["exePath"].Text=found.Executable??"";fields["appUserModelId"].Text=found.AppId??""; }catch(Exception e){description.Text=e.Message;description.ForeColor=FlowTheme.Danger;} };
            save.Click+=delegate { try { CaptureDraft();ClientProfileStore.Default.Save(profiles);DialogResult=DialogResult.OK;Close(); }catch(Exception e){description.Text=e.Message;description.ForeColor=FlowTheme.Danger;} };
            client.SelectedIndex=0;
        }
        private void ShowSelected()
        {
            selected=client.SelectedItem as ClientProfile;if(selected==null)return;
            foreach(var pair in fields)pair.Value.Text=Convert.ToString(typeof(ClientProfile).GetProperty(pair.Key).GetValue(selected,null));
        }
        private void CaptureDraft()
        {
            if(selected==null)return;
            // Validate a copy before updating any profile, preserving drafts on errors.
            var copy=new JavaScriptSerializer().Deserialize<ClientProfile>(new JavaScriptSerializer().Serialize(selected));
            foreach(var pair in fields) {
                var property=typeof(ClientProfile).GetProperty(pair.Key);
                property.SetValue(copy,property.PropertyType==typeof(int)?(object)int.Parse(pair.Value.Text):pair.Value.Text.Trim(),null);
            }
            ClientProfileStore.Validate(profiles.Select(p=>p==selected?copy:p).ToList());
            foreach(var pair in fields) { var property=typeof(ClientProfile).GetProperty(pair.Key);property.SetValue(selected,property.GetValue(copy,null),null); }
        }
    }
}
