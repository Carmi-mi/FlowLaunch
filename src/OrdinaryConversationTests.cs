using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class OrdinaryConversationTests
    {
        private static int checks;
        private static void Check(bool value, string name) { if (!value) throw new Exception(name); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
        private static object Call(object target, string name) { return target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(target, null); }
        private sealed class Session : IClientDeliverySession
        {
            internal readonly List<string> Events = new List<string>();
            internal bool Detached = true, FinalReady = true, Cold, WorkspaceReady = true, ComposerReady = true, Cancel, FailReady, FailNewChat;
            internal string Body, Sent;
            public bool ColdStart { get { return Cold; } }
            public Task Ready() { Events.Add("ready"); if (FailReady) throw new InvalidOperationException("focus changed"); return Task.FromResult(0); }
            public Task<bool> WaitForWorkspaceReady() { Events.Add("workspace-ready"); return Task.FromResult(WorkspaceReady); }
            public Task<bool> SelectNoProject(string label) { Events.Add("detach:" + label); return Task.FromResult(Detached); }
            public Task<bool> WaitForConversationReady() { Events.Add("conversation-ready"); return Task.FromResult(ComposerReady && (FinalReady || !Events.Any(e => e.StartsWith("detach:")))); }
            public Task ConfirmConversation(bool startupBlocked) { Events.Add("confirm-conversation:" + startupBlocked); if (Cancel) throw new InvalidOperationException("cancelled"); return Task.FromResult(0); }
            public Task NewChat() { Events.Add("new-chat"); if (FailNewChat) throw new InvalidOperationException("new chat failed"); return Task.FromResult(0); }
            public Task Key(string key) { Events.Add("key:" + key); return Task.FromResult(0); }
            public Task Wait(int ms) { Events.Add("wait"); return Task.FromResult(0); }
            public Task PasteBody(string body, string paste, string send, int delay) { Events.Add("body"); Body = body; Sent = send; return Task.FromResult(0); }
            public Task<bool> WaitForCodexReady(bool empty) { throw new Exception("Ordinary conversations must not force a project-specific mode"); }
            public Task<bool> FilterProjects(string text) { throw new Exception("Ordinary conversations must not search projects"); }
            public Task<bool> OpenComposerProjectPicker() { throw new Exception("Ordinary conversations must not open a project search"); }
            public Task<bool> SelectProject(string path, string name) { throw new Exception("Ordinary conversations must not select projects"); }
            public Task ConfirmProject(string path, bool newChat, string name) { throw new Exception("Ordinary conversations must not use project confirmation"); }
        }
        private static async Task Routing(string root)
        {
            foreach (var profile in ClientProfileStore.Defaults())
                foreach (bool cold in new[] { false, true })
                    foreach (bool send in new[] { false, true })
                        foreach (string path in new[] { null, "", "  " })
                        {
                            var session = new Session { Cold = cold };
                            await ClientDelivery.Run(session, profile, path, "正文\r\n{{literal}} 🧭", "Ctrl+V", send, "Enter", 100, "must-not-use-a-previous-project");
                            Check(session.Events.Count(e => e == "new-chat") == 1, profile.id + " creates exactly one ordinary conversation");
                            Check(session.Events.IndexOf("workspace-ready") < session.Events.IndexOf("new-chat") && session.Events.IndexOf("new-chat") < session.Events.IndexOf("conversation-ready"), "Readiness precedes creation, then the new empty composer is checked");
                            Check(session.Events.Where(e => e.StartsWith("key:")).All(e => e == "key:" + profile.focusInputKey), "No project, folder or mode shortcuts are emitted");
                            string label = profile.id == "antigravity_app" ? "不关联项目" : "不在项目中工作";
                            Check(session.Events.Skip(2).Take(4).SequenceEqual(new[] { "new-chat", "conversation-ready", "detach:" + label, "conversation-ready" }), "Clear inherited project before trusting a blank draft");
                            Check(session.Body == "正文\r\n{{literal}} 🧭" && session.Sent == (send ? "Enter" : null), "Ordinary routing keeps the exact body and requested send action across startup modes");
                        }
            foreach (var profile in ClientProfileStore.Defaults())
                foreach (bool workspace in new[] { false, true })
                    foreach (bool cold in new[] { false, true })
                        foreach (bool cancel in new[] { false, true })
                        {
                            var session = new Session { Cold = cold, WorkspaceReady = workspace, ComposerReady = false, Cancel = cancel };
                            bool cancelled = false;
                            try { await ClientDelivery.Run(session, profile, null, "ordinary", "Ctrl+V", true, "Enter", 100); }
                            catch (InvalidOperationException) { cancelled = true; }
                            Check(cancelled == cancel && session.Events.Contains("confirm-conversation:" + !workspace), "Blocked startup and missing composer use the correct ordinary-conversation acknowledgement");
                            Check(session.Events.Count(e => e == "new-chat") == (workspace ? 1 : 0), "No navigation occurs before blocked-startup acknowledgement");
                            Check(session.Sent == null && session.Body == (cancel ? null : "ordinary"), "Manual acknowledgement is paste-only and cancellation never pastes");
                        }
            foreach (var profile in ClientProfileStore.Defaults())
                foreach (bool cancel in new[] { false, true })
                foreach (bool detached in new[] { false, true })
                {
                    var session = new Session { Detached = detached, FinalReady = false, Cancel = cancel };
                    try { await ClientDelivery.Run(session, profile, null, "ordinary", "Ctrl+V", true, "Enter", 100); }
                    catch (InvalidOperationException) { if (!cancel) throw; }
                    Check(session.Events.Contains("confirm-conversation:False") && session.Sent == null && session.Body == (cancel ? null : "ordinary"), "Unconfirmed detach or nonempty final composer never automatically sends");
                }
            foreach (string path in new[] { "relative-project", Path.Combine(root, "missing-project") })
            {
                var session = new Session(); bool refused = false;
                try { await ClientDelivery.Run(session, ClientProfileStore.Defaults()[0], path, "body", "Ctrl+V", true, "Enter", 100); }
                catch (ArgumentException) { refused = true; }
                Check(refused && session.Events.Count == 0, "An invalid configured project never silently becomes an ordinary conversation");
            }
            foreach (bool readyFailure in new[] { false, true })
            {
                var session = new Session { FailReady = readyFailure, FailNewChat = !readyFailure }; bool failed = false;
                try { await ClientDelivery.Run(session, ClientProfileStore.Defaults()[0], null, "body", "Ctrl+V", true, "Enter", 100); }
                catch (InvalidOperationException) { failed = true; }
                Check(failed && session.Body == null && session.Events.Count(e => e == "new-chat") <= 1, "Activation or creation failure stops without retrying or pasting");
            }
            foreach (string body in new[] { "", "\0", new string('x', 1000001) })
            {
                var session = new Session(); bool refused = false;
                try { await ClientDelivery.Run(session, ClientProfileStore.Defaults()[0], null, body, "Ctrl+V", true, "Enter", 100); }
                catch (ArgumentException) { refused = true; }
                Check(refused && session.Events.Count == 0, "Invalid ordinary-conversation content fails before activation");
            }
        }
        private static PromptWorkflows.WorkflowDefinition Definition(string name, string directory)
        {
            return new PromptWorkflows.WorkflowDefinition { name = name, directory = directory, templates = new[] {
                new PromptWorkflows.WorkflowTemplate { id = name, name = name, content = "正文：{{任务描述}}" }
            } };
        }
        private static void Interface(string root)
        {
            string projectRoot = Path.Combine(root, "project"); Directory.CreateDirectory(projectRoot);
            string bundle = Path.Combine(root, "defaults.json");
            File.WriteAllText(bundle, new JavaScriptSerializer().Serialize(new[] {
                Definition("GENERAL", null), Definition("EMPTY", ""), Definition("SPACES", "  "),
                Definition("PROJECT_A", projectRoot), Definition("PROJECT_B", projectRoot), Definition("MISSING", Path.Combine(root, "not-installed"))
            }));
            var store = new WorkflowStore(Path.Combine(root, "workflows.json"), bundle, root);
            Check(store.DirectoryFor(store.Load()[0]) == root && store.ProjectDirectoryFor(store.Load()[0]) == null, "The delivery project lookup does not inherit the storage root fallback");
            using (var form = new PromptComposer("GENERAL", store.Templates(store.Load()).Where(t => t.Tags.Contains("GENERAL")).ToList(), root, new FillingPresetStore(Path.Combine(root, "presets.json")), store))
            {
                form.Opacity = 0; form.Show(); Application.DoEvents();
                var client = Field<FlowSelect>(form, "deliveryClient"); var target = Field<FlowSelect>(form, "deliveryProject");
                var workflows = Field<ListBox>(form, "workflows");
                Action<string> select = name => { workflows.SelectedItem = workflows.Items.Cast<PromptWorkflows.WorkflowDefinition>().Single(w => w.name == name); Application.DoEvents(); };
                foreach (string name in new[] { "GENERAL", "EMPTY", "SPACES" })
                {
                    select(name);
                    foreach (int index in new[] { 1, 2, 3, 0, 2 })
                    {
                        client.SelectedIndex = index;
                        Check(!target.Enabled && target.SelectedIndex == -1 && target.Placeholder == "普通会话", "A missing directory disables project selection across every target Agent");
                        Check(target.Items.Cast<DeliveryProject>().Select(p => p.Name).SequenceEqual(new[] { "PROJECT_A", "PROJECT_B", "MISSING" }), "Only workflows with an explicit directory appear as project candidates");
                    }
                    target.SelectedIndex = 1;
                    Check(Call(form, "ResolveDeliveryProject") == null && target.SelectedIndex == -1, "Delivery ignores an injected or stale project for an unconfigured workflow");
                }
                select("PROJECT_A");
                Check(target.Enabled && ((DeliveryProject)target.SelectedItem).Name == "PROJECT_A", "A configured workflow selects its own name even when directories are shared");
                target.SelectedIndex = 1;
                Check(((DeliveryProject)Call(form, "ResolveDeliveryProject")).Name == "PROJECT_B", "An explicitly selected, configured alternative remains supported");
                select("GENERAL");
                Check(!target.Enabled && target.SelectedItem == null && Call(form, "ResolveDeliveryProject") == null, "Switching to a no-directory workflow clears the previous project binding");
                select("MISSING"); bool missingRejected = false;
                try { Call(form, "ResolveDeliveryProject"); } catch (TargetInvocationException error) { missingRejected = error.InnerException is ArgumentException; }
                Check(missingRejected, "A configured but missing directory remains an error rather than becoming an unrelated project");
                select("PROJECT_A");
                var edited = store.Edit(); edited.Workflows.Single(w => w.name == "PROJECT_A").directory = ""; store.Save(edited);
                Check(Call(form, "ResolveDeliveryProject") == null && !target.Enabled, "Removing a directory on disk disables stale project selection before delivery");
                Call(form, "LoadDeliveryTargets");
                Check(!target.Items.Cast<DeliveryProject>().Any(p => p.Name == "PROJECT_A"), "Reload excludes a workflow whose directory was cleared");
                edited = store.Edit(); edited.Workflows.Single(w => w.name == "PROJECT_A").directory = projectRoot; store.Save(edited);
                Call(form, "LoadDeliveryTargets");
                Check(target.Enabled && ((DeliveryProject)target.SelectedItem).Name == "PROJECT_A", "Adding a directory re-enables project selection without recreating the window");
                IntPtr handle = form.Handle;
                var cancelled = InlinePages.ShowAsync(form, new ConversationHandoff("Fixture", true, "不关联项目"));
                Check(form.ActiveInlinePage is ConversationHandoff && !form.ActiveInlinePage.TopLevel && form.ActiveInlinePage.TopLevelControl == form, "Ordinary-conversation handoff uses the existing window");
                form.CloseInlinePage(DialogResult.Cancel);
                Check(cancelled.IsCompleted && cancelled.Result == DialogResult.Cancel && form.Handle == handle, "Canceling ordinary-conversation confirmation preserves the root window");
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            try
            {
                Application.EnableVisualStyles(); Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                string root = Path.Combine(args[0], "ordinary-conversations-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                Routing(root).GetAwaiter().GetResult(); Interface(root);
                Console.WriteLine("PASS: " + checks + " optional-project and ordinary-conversation checks; isolated fixtures only, no real Agent messages."); return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }
}
