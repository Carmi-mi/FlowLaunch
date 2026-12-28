using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace FlowLaunch
{
    internal static class CommunityTests
    {
        private static int checks;
        private static readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private static readonly HashSet<string> apiActions = new HashSet<string>(StringComparer.Ordinal);
        private delegate bool WindowCallback(IntPtr handle, IntPtr state);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder title, int capacity);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr handle, int command);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle, int message, IntPtr wp, IntPtr lp);
        private static void Check(bool value, string label) { if (!value) throw new Exception(label); checks++; }
        private static Dictionary<string, object> Object(object value) { return (Dictionary<string, object>)value; }
        private static Process Start(string exe, string data, string arguments)
        {
            var info = new ProcessStartInfo(exe, arguments) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(exe) };
            info.EnvironmentVariables["FLOWLAUNCH_PROMPTS_DATA_DIR"] = data;
            info.EnvironmentVariables["FLOWLAUNCH_WORKFLOW_ROOT"] = Path.Combine(data, "must-ignore-full-edition-root");
            info.EnvironmentVariables.Remove("FLOWLAUNCH_PROMPTS_WORKFLOW_ROOT");
            return Process.Start(info);
        }
        private static void Command(string exe, string data, string arguments)
        {
            using (var process = Start(exe, data, arguments))
            {
                if (!process.WaitForExit(8000)) { process.Kill(); throw new Exception("Community command timed out"); }
                Check(process.ExitCode == 0, "Community command exits successfully: " + arguments.Split(' ')[0]);
            }
        }
        private static Dictionary<string, object> Api(string exe, string data, string files, object request, bool ok)
        {
            string token = Guid.NewGuid().ToString("N");
            string input = Path.Combine(files, token + " request.json"), output = Path.Combine(files, token + " response.json");
            apiActions.Add((string)Object(json.DeserializeObject(json.Serialize(request)))["action"]);
            File.WriteAllText(input, json.Serialize(request), new UTF8Encoding(false));
            using (var process = Start(exe, data, "--api \"" + input + "\" --response \"" + output + "\""))
            {
                if (!process.WaitForExit(8000)) { process.Kill(); throw new Exception("Community API timed out"); }
                var response = Object(json.DeserializeObject(File.ReadAllText(output, Encoding.UTF8)));
                Check((bool)response["ok"] == ok && process.ExitCode == (ok ? 0 : 1), "API ok and exit code agree");
                return response;
            }
        }
        private static void PackageChecks(string exe, string root)
        {
            Assembly package = Assembly.LoadFrom(exe);
            foreach (string type in new[] { "Program", "DockContext", "UnifiedDockWindow", "WorkspaceTarget", "PortalViewHost", "ServicePageHost" })
                Check(package.GetType("FlowLaunch." + type) == null, "Full-edition type is absent: " + type);
            Check(package.GetType("FlowLaunch.PromptToolProgram") != null && package.GetType("FlowLaunch.CommunityProgram") == null, "FlowLaunch entry point contains no edition label");
            Check(!package.GetReferencedAssemblies().Any(a => a.Name.IndexOf("WebView", StringComparison.OrdinalIgnoreCase) >= 0), "Community binary has no WebView dependency");
            Check(package.GetManifestResourceNames().OrderBy(name=>name).SequenceEqual(new[] { "FlowLaunch.ico", "FlowMark.png" }), "Only the shared brand artwork and multi-size application icon are embedded");
            Check(package.GetType("FlowLaunch.ClientDelivery") != null && package.GetType("FlowLaunch.ClientSettingsDialog") != null,"Shipped binary includes client delivery and settings");
            Check(ClientProfileStore.Defaults().Select(p=>p.id).SequenceEqual(new[]{"antigravity_app","codex_desktop","zcode_desktop"}),"Public defaults expose the three verified clients");
            var store = new WorkflowStore(Path.Combine(root, "projection", "workflows.json"), Path.Combine(Path.GetDirectoryName(exe), "workflows.json"), Path.GetDirectoryName(exe));
            var document = store.Edit(); store.Validate(document);
            Check(document.Workflows.Select(w => w.name).SequenceEqual(new[] { "WRITING", "CODING" }) && document.Workflows.Sum(w => w.templates.Length) == 3, "Package contains only three generic examples");
            var projected = store.Templates(document.Workflows);
            Check(projected.All(t => t.Content == document.Workflows.SelectMany(w => w.templates).Single(item => item.id == t.SourceId).content), "No path or project instructions are injected into community prompts");
            Check(projected.Where(t => t.Variables.ContainsKey("输出语言")).Count() == 3, "Generic examples share choices by variable name");
            Check(document.SharedVariables.Count == 2 && !File.Exists(store.UserPath), "Sample reads do not persist user configuration");
            Check(document.Workflows.All(w => w.directory == "") && document.SharedVariables["表达风格"].optional, "Generic examples demonstrate optional directory and independently optional choices");
        }
        private static void ProfileChecks(string root)
        {
            Environment.SetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR", null);
            Check(FlowProfile.DataDirectory == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlowLaunch", "Prompts"), "Default prompt profile is separate from full edition");
            string data = Path.Combine(root, "profile");
            Environment.SetEnvironmentVariable("FLOWLAUNCH_PROMPTS_DATA_DIR", data);
            Environment.SetEnvironmentVariable("FLOWLAUNCH_WORKFLOW_ROOT", Path.Combine(root, "full-edition-only"));
            Environment.SetEnvironmentVariable("FLOWLAUNCH_PROMPTS_WORKFLOW_ROOT", null);
            Check(WorkflowStore.Default.Root == Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory), "Full-edition environment override is ignored");
            Check(WorkflowStore.Default.UserPath == Path.Combine(data, "workflows.json") && FillingPresetStore.Default.Path == Path.Combine(data, "filling-presets.json"), "Templates and presets use the same isolated community profile");
            Check(FlowProfile.PresetMutexName.Contains("Prompts") && PromptToolProgram.MutexName.Contains("Prompts") && PromptToolProgram.ExitEventName.Contains("Prompts"), "Process signals and preset lock are separate");
            var presets = FillingPresetStore.Default;
            var saved = presets.Save("WRITING", "example-organize", "简体中文/简洁/输入", new Dictionary<string, string> { { "输入内容", "中文\n\"引号\" {{原样}}" } });
            var updated = presets.Update("WRITING", "example-organize", saved.id, "English/正式/更新", new Dictionary<string, string> { { "输入内容", "更新" } });
            Check(updated.id == saved.id && updated.created_at == saved.created_at && presets.List("WRITING", "example-organize").Count == 1, "Community presets update in place");
            Check(presets.Delete("WRITING", "example-organize", saved.id) && presets.List("WRITING", "example-organize").Count == 0, "Community presets can be deleted");
        }
        private static void ApiChecks(string exe, string root)
        {
            string data = Path.Combine(root, "api-data"), files = Path.Combine(root, "中文 请求文件"); Directory.CreateDirectory(files);
            var schema = Api(exe, data, files, new { action = "schema" }, true);
            Check((bool)Object(schema["result"])["optional_variables"] && (bool)Object(schema["result"])["workflow_directory_optional"], "Packaged schema advertises optional variables and working directories");
            var registeredActions = ((object[])Object(schema["result"])["actions"]).Cast<string>().Concat(new[] { "schema" }).ToArray();
            Check((string)Object(schema["result"])["config"] == Path.Combine(data, "workflows.json"), "Packaged API targets only its community profile");
            var listed = Api(exe, data, files, new { action = "workflow.list" }, true);
            Check(((object[])listed["result"]).Length == 2 && !File.Exists(Path.Combine(data, "workflows.json")), "First-run API lists samples without modifying profile");
            var added = Api(exe, data, files, new { action = "workflow.upsert", if_revision = listed["revision"], data = new { name = "CUSTOM", directory = root } }, true);
            string body = "中文提示词\n\"引号\"与大括号 {{内容}} / {{输出语言}}";
            var template = Api(exe, data, files, new { action = "template.upsert", workflow = "CUSTOM", if_revision = added["revision"], template = new { name = "社区测试", content = body } }, true);
            string id = (string)Object(template["result"])["id"];
            Check(!string.IsNullOrWhiteSpace(id), "API generates stable template identity");
            var resolved = Api(exe, data, files, new { action = "template.resolve", workflow = "CUSTOM", template_id = id }, true);
            Check((string)Object(resolved["result"])["content"] == body && Object(Object(resolved["result"])["variables"]).ContainsKey("输出语言"), "Chinese, quotes, newlines and shared definitions survive the packaged API");
            var conflict = Api(exe, data, files, new { action = "template.upsert", workflow = "CUSTOM", if_revision = listed["revision"], template = new { id = id, content = "不得覆盖" } }, false);
            Check(((string)conflict["error"]).Contains("revision_conflict"), "Stale revisions are rejected");
            var current = Api(exe, data, files, new { action = "template.get", workflow = "CUSTOM", template_id = id }, true);
            Check((string)Object(current["result"])["content"] == body, "Conflict preserves saved content");
            Api(exe, data, files, new { action = "variable.upsert", variable = "输出语言", if_revision = current["revision"], definition = new { type = "select", options = new[] { "简体中文", "English", "日本語" }, @default = "English" } }, true);
            resolved = Api(exe, data, files, new { action = "template.resolve", workflow = "CUSTOM", template_id = id }, true);
            Check((string)Object(Object(Object(resolved["result"])["variables"])["输出语言"])["default"] == "English", "Updating shared options affects arbitrary same-name templates");
            Check(File.Exists(Path.Combine(data, "workflows.json.bak")), "Community API saves retain backup");
            var workflow = Api(exe, data, files, new { action = "workflow.get", workflow = "CUSTOM" }, true);
            Check((string)Object(workflow["result"])["directory"] == root, "Packaged workflow get preserves directory");
            var renamed = Api(exe, data, files, new { action = "workflow.upsert", workflow = "CUSTOM", if_revision = workflow["revision"], data = new { name = "RENAMED" } }, true);
            Check((string)Object(renamed["result"])["directory"] == root, "Renaming a workflow preserves its directory");
            var templates = Api(exe, data, files, new { action = "template.list", workflow = "RENAMED" }, true);
            Check(((object[])templates["result"]).Length == 1 && (string)Object(((object[])templates["result"])[0])["id"] == id, "Template list preserves identity after workflow rename");
            var changed = Api(exe, data, files, new { action = "template.upsert", workflow = "RENAMED", if_revision = templates["revision"], template = new { id = id, name = "更新名称" } }, true);
            Check((string)Object(changed["result"])["id"] == id && (string)Object(changed["result"])["content"] == body, "Partial template update preserves identity and omitted content");
            var variables = Api(exe, data, files, new { action = "variable.list" }, true);
            Check(Object(variables["result"]).ContainsKey("输出语言"), "Packaged shared variable list includes the configured rule");
            var temporary = Api(exe, data, files, new { action = "variable.upsert", variable = "临时变量", if_revision = variables["revision"], definition = new { type = "select", options = new[] { "一", "二" }, @default = "一" } }, true);
            var fetched = Api(exe, data, files, new { action = "variable.get", variable = "临时变量" }, true);
            Check((string)Object(fetched["result"])["default"] == "一", "Packaged shared variable get returns its default");
            var removed = Api(exe, data, files, new { action = "variable.delete", variable = "临时变量", if_revision = temporary["revision"] }, true);
            var rejected = Api(exe, data, files, new { action = "variable.delete", variable = "输出语言", if_revision = removed["revision"] }, false);
            Check(((string)rejected["error"]).Contains("shared_variable_in_use"), "Deleting a referenced shared rule is rejected");
            rejected = Api(exe, data, files, new { action = "variable.upsert", variable = "输出语言", definition = new { type = "select", options = new[] { "English" }, @default = "invalid" } }, false);
            fetched = Api(exe, data, files, new { action = "variable.get", variable = "输出语言" }, true);
            Check((string)Object(fetched["result"])["default"] == "English" && ((object[])Object(fetched["result"])["options"]).Length == 3, "Invalid options are rejected without corrupting saved rules");
            var deleted = Api(exe, data, files, new { action = "template.delete", workflow = "RENAMED", template_id = id, if_revision = fetched["revision"] }, true);
            var missing = Api(exe, data, files, new { action = "template.get", workflow = "RENAMED", template_id = id }, false);
            Check(((string)missing["error"]).Contains("template_not_found"), "Deleted templates are no longer accessible");
            var cleaned = Api(exe, data, files, new { action = "cleanup", if_revision = deleted["revision"] }, true);
            Api(exe, data, files, new { action = "workflow.delete", workflow = "RENAMED", if_revision = cleaned["revision"] }, true);
            listed = Api(exe, data, files, new { action = "workflow.list" }, true);
            Check(((object[])listed["result"]).Length == 2, "CRUD cleanup preserves unrelated sample workflows");
            missing = Api(exe, data, files, new { action = "workflow.get", workflow = "RENAMED" }, false);
            Check(((string)missing["error"]).Contains("workflow_not_found"), "Deleted workflow returns its documented error");
            missing = Api(exe, data, files, new { action = "variable.get", variable = "临时变量" }, false);
            Check(((string)missing["error"]).Contains("variable_not_found"), "Deleted shared rule returns its documented error");
            Check(apiActions.SetEquals(registeredActions), "Every registered API action was exercised against the shipped executable");
            Console.WriteLine("PASS: all " + registeredActions.Length + " API actions exercised against the shipped executable, including revisions and validation failures.");
        }
        private static void OptionalApiChecks(string exe, string root)
        {
            string data = Path.Combine(root, "optional-api-data"), files = Path.Combine(root, "optional-api-files"); Directory.CreateDirectory(files);
            var created = Api(exe, data, files, new { action = "workflow.upsert", data = new { name = "OPTIONAL" } }, true);
            Check((string)Object(created["result"])["directory"] == "", "Shipped API creates a workflow with a name and no working directory");
            var shared = Api(exe, data, files, new { action = "variable.upsert", variable = "语气", if_revision = created["revision"], definition = new { type = "select", optional = true, options = new[] { "简洁", "正式" } } }, true);
            var template = Api(exe, data, files, new { action = "template.upsert", workflow = "OPTIONAL", if_revision = shared["revision"], template = new { name = "选填示例", content = "任务：{{内容}}\n补充要求：{{补充要求}}\n语气：{{语气}}", variables = new Dictionary<string, object> { { "补充要求", new { type = "text", optional = true } } } } }, true);
            string id = (string)Object(template["result"])["id"];
            var resolved = Api(exe, data, files, new { action = "template.resolve", workflow = "OPTIONAL", template_id = id }, true);
            var definitions = Object(Object(resolved["result"])["variables"]);
            Check((bool)Object(definitions["补充要求"])["optional"] && (bool)Object(definitions["语气"])["optional"], "Shipped API preserves local and inherited optional metadata");
            Check(Object(definitions["语气"])["default"] == null && ((object[])Object(definitions["语气"])["options"]).Length == 2, "Blank optional choice is UI-only and does not pollute business options");
            var changed = Api(exe, data, files, new { action = "workflow.upsert", workflow = "OPTIONAL", if_revision = resolved["revision"], data = new { directory = root } }, true);
            var cleared = Api(exe, data, files, new { action = "workflow.upsert", workflow = "OPTIONAL", if_revision = changed["revision"], data = new { directory = "" } }, true);
            Check((string)Object(cleared["result"])["directory"] == "", "Shipped API can clear a previously selected working directory");
        }
        private static IntPtr Find(int pid, string title)
        {
            IntPtr result = IntPtr.Zero;
            EnumWindows(delegate(IntPtr handle, IntPtr state)
            {
                uint owner; GetWindowThreadProcessId(handle, out owner);
                if (owner != pid || !IsWindowVisible(handle)) return true;
                var text = new StringBuilder(256); GetWindowText(handle, text, text.Capacity);
                if (text.ToString() == title) { result = handle; return false; }
                return true;
            }, IntPtr.Zero);
            return result;
        }
        private static IntPtr Wait(int pid, string title)
        {
            for (int i = 0; i < 80; i++) { var handle = Find(pid, title); if (handle != IntPtr.Zero) return handle; Thread.Sleep(60); }
            EnumWindows(delegate(IntPtr handle, IntPtr state) { uint owner; GetWindowThreadProcessId(handle, out owner); if (owner == pid) { var text = new StringBuilder(256); GetWindowText(handle, text, text.Capacity); Console.Error.WriteLine("Window: " + text + "; visible=" + IsWindowVisible(handle)); } return true; }, IntPtr.Zero);
            throw new Exception("Community window did not appear: " + title);
        }
        private static void Click(IntPtr handle, int x, int y, int duration)
        {
            var point = new IntPtr((y << 16) | (x & 65535));
            if (!PostMessage(handle, 0x201, new IntPtr(1), point)) throw new Exception("Mouse-down post failed");
            Thread.Sleep(duration);
            if (!PostMessage(handle, 0x202, IntPtr.Zero, point)) throw new Exception("Mouse-up post failed");
            Thread.Sleep(180);
        }
        private static void LiveChecks(string exe, string root)
        {
            string data = Path.Combine(root, "live-data");
            using (var process = Start(exe, data, "--background"))
            {
                try
                {
                    var sphere = Wait(process.Id, "FlowLaunch · 启流悬浮球");
                    Console.WriteLine("Community live: short click opens wheel");
                    Click(sphere, FlowTheme.P(24), FlowTheme.P(24), 35); var wheel = Wait(process.Id, "FlowLaunch · 启流 · 工作流");
                    Check(Find(process.Id, "FlowLaunch · 研投双生工作台") == IntPtr.Zero, "Community sphere opens prompts without a workspace window");
                    Click(wheel, FlowTheme.P(70), FlowTheme.P(70), 35); sphere = Wait(process.Id, "FlowLaunch · 启流悬浮球");
                    Check(Find(process.Id, "FlowLaunch · 启流 · 工作流") == IntPtr.Zero, "Community wheel center simply restores the sphere");
                    Console.WriteLine("Community live: long press opens wheel");
                    Click(sphere, FlowTheme.P(24), FlowTheme.P(24), 650); wheel = Wait(process.Id, "FlowLaunch · 启流 · 工作流");
                    Check(wheel != IntPtr.Zero, "Long press opens the same prompt tool");
                    Click(wheel, FlowTheme.P(70), FlowTheme.P(26), 35); var composer = Wait(process.Id, "FlowLaunch · 启流 · WRITING");
                    Check(composer != IntPtr.Zero && Find(process.Id, "FlowLaunch · 启流悬浮球") != IntPtr.Zero, "Selecting a workflow opens its composer and restores sphere");
                    ShowWindow(composer, 6); Thread.Sleep(120); Click(sphere, FlowTheme.P(24), FlowTheme.P(24), 35);
                    for (int i = 0; i < 30 && IsIconic(composer); i++) Thread.Sleep(50);
                    Check(!IsIconic(composer), "Sphere restores existing minimized prompt composer");
                    string liveFiles = Path.Combine(root, "live-api"); Directory.CreateDirectory(liveFiles);
                    var liveRead = Api(exe, data, liveFiles, new { action = "workflow.list" }, true);
                    Check(((object[])liveRead["result"]).Length == 2 && !process.HasExited && IsWindowVisible(composer), "API remains available while the tool UI is running");
                    Command(exe, data, "--open");
                    Check(!process.HasExited, "Second launch signals the existing community process");
                    Command(exe, data, "--manage"); Wait(process.Id, "FlowLaunch · 启流 · 工作流与提示词管理");
                    Check(!File.Exists(Path.Combine(data, "workflows.json")), "Opening sample UI does not silently persist or import configuration");
                    Command(exe, data, "--exit");
                    Check(process.WaitForExit(5000), "Community process exits through its own signal");
                }
                finally
                {
                    if (!process.HasExited)
                    {
                        try { Command(exe, data, "--exit"); } catch { }
                        if (!process.WaitForExit(2000)) process.Kill();
                    }
                }
            }
        }
        [STAThread] private static int Main(string[] args)
        {
            try
            {
                SetProcessDPIAware();
                string root = Path.Combine(args[1], "community-fixture-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                PackageChecks(args[0], root); ProfileChecks(root); ApiChecks(args[0], root); OptionalApiChecks(args[0], root); LiveChecks(args[0], root);
                Console.WriteLine("PASS: " + checks + " community checks; packaged binary/API/UI, isolated profiles, generic examples, no workspace code, no Agent delivery or pointer movement."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
