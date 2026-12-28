using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("FlowLaunch · 启流")]
[assembly: AssemblyProduct("FlowLaunch · 启流")]
[assembly: AssemblyDescription("Desktop AI workflow launcher")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]

namespace FlowLaunch
{
    internal static class PromptToolProgram
    {
        internal const string Version = "2.1.0";
        internal const string MutexName = @"Local\FlowLaunch.Prompts.Singleton.v1";
        internal const string OpenEventName = @"Local\FlowLaunch.Prompts.Open.v1";
        internal const string ManageEventName = @"Local\FlowLaunch.Prompts.Manage.v1";
        internal const string ExitEventName = @"Local\FlowLaunch.Prompts.Exit.v1";
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        private static string ValueAfter(string[] args, string key)
        {
            int index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
        [STAThread] private static int Main(string[] args)
        {
            string request = ValueAfter(args, "--api");
            if (request != null)
            {
                string response = ValueAfter(args, "--response");
                if(response==null)return 2;
                FlowProfile.PrepareProfile();return WorkflowApi.Run(request,response);
            }
            string[] allowed = { "--open", "--manage", "--background", "--exit" };
            if (args.Any(a => !allowed.Contains(a))) return 2;
            bool owner;
            using (var mutex = new Mutex(true, MutexName, out owner))
            {
                if (!owner || args.Contains("--exit"))
                {
                    string signal = args.Contains("--exit") ? ExitEventName : args.Contains("--manage") ? ManageEventName : OpenEventName;
                    try { using (var handle = EventWaitHandle.OpenExisting(signal)) handle.Set(); }
                    catch (WaitHandleCannotBeOpenedException) { }
                    return 0;
                }
                try
                {
                    FlowProfile.PrepareProfile();SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                    using (var context = new PromptToolContext(args.Contains("--manage"), !args.Contains("--background"))) Application.Run(context);
                    return 0;
                }
                catch (Exception e) { MessageBox.Show(e.Message, "FlowLaunch · 启流启动失败"); return 1; }
            }
        }
    }

    internal sealed class PromptToolContext : ApplicationContext
    {
        private readonly DockSphere sphere;
        private readonly Icon icon;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly EventWaitHandle openSignal, manageSignal, exitSignal;
        private readonly RegisteredWaitHandle openWait, manageWait, exitWait;
        private bool exiting;

        internal PromptToolContext(bool manage, bool open)
        {
            Directory.CreateDirectory(FlowProfile.DataDirectory);
            icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
            sphere = new DockSphere(FlowTheme.LoadCrest(), Path.Combine(FlowProfile.DataDirectory, "position.txt"));
            sphere.Text = "FlowLaunch · 启流悬浮球"; sphere.Icon = icon;
            sphere.OpenRequested += delegate { OpenPrompts(); };
            sphere.WorkflowsRequested += delegate { OpenPrompts(); };
            menu = new ContextMenuStrip();
            menu.Items.Add("打开提示词工具", null, delegate { OpenPrompts(); });
            menu.Items.Add("管理工作流与提示词…", null, delegate { PromptWorkflows.OpenManager(sphere); });
            menu.Items.Add(new ToolStripSeparator());
            var toggle = new ToolStripMenuItem("隐藏悬浮球");
            toggle.Click += delegate { sphere.Visible = !sphere.Visible; };
            menu.Items.Add(toggle);
            menu.Opening += delegate { toggle.Text = sphere.Visible ? "隐藏悬浮球" : "显示悬浮球"; };
            menu.Items.Add("退出 FlowLaunch · 启流", null, delegate { ExitThread(); });
            sphere.DockMenu = menu;
            tray = new NotifyIcon { Icon = icon, Text = "FlowLaunch · 启流", ContextMenuStrip = menu, Visible = true };
            tray.DoubleClick += delegate { OpenPrompts(); };
            openSignal = new EventWaitHandle(false, EventResetMode.AutoReset, PromptToolProgram.OpenEventName);
            manageSignal = new EventWaitHandle(false, EventResetMode.AutoReset, PromptToolProgram.ManageEventName);
            exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, PromptToolProgram.ExitEventName);
            sphere.Show();
            openWait = ThreadPool.RegisterWaitForSingleObject(openSignal, delegate { Dispatch(OpenPrompts); }, null, Timeout.Infinite, false);
            manageWait = ThreadPool.RegisterWaitForSingleObject(manageSignal, delegate { Dispatch(delegate { PromptWorkflows.OpenManager(sphere); }); }, null, Timeout.Infinite, false);
            exitWait = ThreadPool.RegisterWaitForSingleObject(exitSignal, delegate { Dispatch(ExitThread); }, null, Timeout.Infinite, false);
            if (manage || open) Dispatch(delegate { if (manage) PromptWorkflows.OpenManager(sphere); else OpenPrompts(); });
        }
        private void Dispatch(Action action)
        {
            if (exiting || sphere.IsDisposed) return;
            try { sphere.BeginInvoke((MethodInvoker)delegate { if (!exiting) action(); }); }
            catch (InvalidOperationException) { if (!exiting) throw; }
        }
        private void OpenPrompts()
        {
            sphere.Show(); PromptWorkflows.Show(sphere);
        }
        protected override void ExitThreadCore()
        {
            exiting = true;
            openWait.Unregister(null); manageWait.Unregister(null); exitWait.Unregister(null);
            tray.Visible = false; tray.Dispose();
            foreach (Form form in Application.OpenForms.Cast<Form>().ToArray()) form.Dispose();
            menu.Dispose(); icon.Dispose();
            openSignal.Dispose(); manageSignal.Dispose(); exitSignal.Dispose();
            base.ExitThreadCore();
        }
    }
}
