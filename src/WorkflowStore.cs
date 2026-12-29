using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace FlowLaunch
{
    internal sealed class WorkflowDocument
    {
        internal List<PromptWorkflows.WorkflowDefinition> Workflows;
        internal string Revision;
        internal Dictionary<string, VariableDefinition> SharedVariables;
    }

    internal sealed class StoredWorkflowDocument
    {
        public int version { get; set; }
        public List<PromptWorkflows.WorkflowDefinition> workflows { get; set; }
        public Dictionary<string, VariableDefinition> shared_variables { get; set; }
    }

    internal sealed class WorkflowStore
    {
        internal readonly string UserPath, BundledPath, Root;
        internal WorkflowStore(string userPath, string bundledPath, string root)
        {
            UserPath = Path.GetFullPath(userPath); BundledPath = Path.GetFullPath(bundledPath); Root = Path.GetFullPath(root);
        }
        internal static WorkflowStore Default
        {
            get
            {
                string root = Environment.GetEnvironmentVariable(FlowProfile.WorkflowRootVariable);
                if(string.IsNullOrWhiteSpace(root))root=Environment.GetEnvironmentVariable("JANUS_PROMPTS_WORKFLOW_ROOT");
                if (string.IsNullOrWhiteSpace(root))
                {
                    root = AppDomain.CurrentDomain.BaseDirectory;
                }
                return new WorkflowStore(Path.Combine(FlowProfile.DataDirectory, "workflows.json"), Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "workflows.json"), root);
            }
        }
        private static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }; }
        internal List<PromptWorkflows.WorkflowDefinition> Load()
        {
            return Edit().Workflows;
        }
        private WorkflowDocument Parse(string text, string revision)
        {
            bool legacy = text.TrimStart().StartsWith("[", StringComparison.Ordinal);
            List<PromptWorkflows.WorkflowDefinition> definitions;
            Dictionary<string, VariableDefinition> shared;
            if (legacy) { definitions = Json().Deserialize<List<PromptWorkflows.WorkflowDefinition>>(text); shared = null; }
            else
            {
                var stored = Json().Deserialize<StoredWorkflowDocument>(text);
                if (stored == null || stored.version != 2 || stored.shared_variables == null) throw new IOException("工作流配置版本或格式不受支持。");
                definitions = stored.workflows; shared = stored.shared_variables;
            }
            string path = File.Exists(UserPath) ? UserPath : BundledPath;
            if (definitions == null) throw new IOException("工作流配置格式不正确：" + path);
            foreach (var workflow in definitions)
            {
                if (workflow == null || string.IsNullOrWhiteSpace(workflow.name)) throw new IOException("工作流配置缺少名称：" + path);
                workflow.include_promptdock = false;
                workflow.templates = (workflow.templates ?? new PromptWorkflows.WorkflowTemplate[0]).Where(t => t != null && !(t.id ?? "").StartsWith("promptdock:", StringComparison.Ordinal) && !(string.IsNullOrEmpty(t.id) && (t.name ?? "").StartsWith("令匣 · ", StringComparison.Ordinal))).ToArray();
                foreach (var template in workflow.templates)
                    if (template != null && string.IsNullOrEmpty(template.id)) template.id = "local:" + template.name;
            }
            if (legacy) shared = FlowLaunch.SharedVariables.ImportLegacy(definitions);
            FlowLaunch.SharedVariables.Validate(shared);
            foreach (var workflow in definitions) workflow.SharedDefinitions = shared;
            return new WorkflowDocument { Workflows = definitions, SharedVariables = shared, Revision = revision };
        }
        internal string DirectoryFor(PromptWorkflows.WorkflowDefinition workflow) { return string.IsNullOrWhiteSpace(workflow.directory) ? Root : Path.GetFullPath(Path.Combine(Root, workflow.directory)); }
        internal string ProjectDirectoryFor(PromptWorkflows.WorkflowDefinition workflow)
        {
            return workflow == null || string.IsNullOrWhiteSpace(workflow.directory) ? null : DirectoryFor(workflow);
        }
        internal static List<PromptWorkflows.WorkflowTemplate> Effective(PromptWorkflows.WorkflowDefinition workflow, IEnumerable<PromptWorkflows.WorkflowDefinition> all, IEnumerable<PromptTemplate> shared)
        {
            return (workflow.templates ?? new PromptWorkflows.WorkflowTemplate[0]).Where(t => t != null && !(t.id ?? "").StartsWith("promptdock:", StringComparison.Ordinal)).Select(t => new PromptWorkflows.WorkflowTemplate { id = t.id, name = t.name, content = t.content, variables = t.variables }).ToList();
        }
        internal WorkflowDocument Edit()
        {
            // Capture the revision before reading so a concurrent save is never overwritten.
            string revision = File.Exists(UserPath) ? File.ReadAllText(UserPath, Encoding.UTF8) : null;
            var document = Parse(revision ?? File.ReadAllText(BundledPath, Encoding.UTF8), revision);
            var workflows = document.Workflows; var shared = new List<PromptTemplate>();
            foreach (var workflow in workflows)
            {
                workflow.templates = Effective(workflow, workflows, shared).ToArray();
                workflow.include_promptdock = false;
            }
            return document;
        }
        internal List<PromptTemplate> Templates(IEnumerable<PromptWorkflows.WorkflowDefinition> definitions)
        {
            var workflows = definitions.ToList(); var shared = new List<PromptTemplate>(); var result = new List<PromptTemplate>();
            foreach (var workflow in workflows)
            {
                string path = DirectoryFor(workflow);
                foreach (var template in Effective(workflow, workflows, shared))
                    if (!string.IsNullOrWhiteSpace(template.name) && !string.IsNullOrWhiteSpace(template.content)) result.Add(new PromptTemplate { Name = template.name, Content = template.content, ProjectPath = path, SourceId = template.id, Variables = FlowLaunch.SharedVariables.Resolve(template.content, template.variables, workflow.SharedDefinitions), Tags = new[] { workflow.name } });
            }
            return result;
        }
        internal void Validate(WorkflowDocument document)
        {
            if (document.SharedVariables == null) document.SharedVariables = new Dictionary<string, VariableDefinition>();
            FlowLaunch.SharedVariables.Validate(document.SharedVariables);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var workflow in document.Workflows)
            {
                workflow.SharedDefinitions = document.SharedVariables;
                workflow.name = (workflow.name ?? "").Trim();
                if (!Regex.IsMatch(workflow.name, @"^[\p{L}][\p{L}\p{N} _.-]{0,39}$")) throw new ArgumentException("工作流名称请使用 1–40 个中英文字母、数字、空格、下划线、点或连字符，并以文字开头。");
                if (!names.Add(workflow.name)) throw new ArgumentException("工作流名称重复：" + workflow.name);
                if (!string.IsNullOrWhiteSpace(workflow.directory)) DirectoryFor(workflow);
                var ids = new HashSet<string>(StringComparer.Ordinal);
                foreach (var template in workflow.templates ?? new PromptWorkflows.WorkflowTemplate[0])
                {
                    if (template == null || string.IsNullOrWhiteSpace(template.name) || string.IsNullOrWhiteSpace(template.content)) throw new ArgumentException(workflow.name + " 中有未填写名称或正文的提示词。");
                    template.name = template.name.Trim();
                    if (template.name.Length > 100 || template.name.IndexOf('\0') >= 0 || template.content.IndexOf('\0') >= 0) throw new ArgumentException("提示词名称过长或内容含空字符：" + template.name);
                    if (string.IsNullOrEmpty(template.id)) template.id = Guid.NewGuid().ToString("N");
                    if (template.id.StartsWith("promptdock:", StringComparison.Ordinal)) throw new ArgumentException("提示词标识使用了已停用的外部导入前缀。");
                    VariableDefinition.Validate(new PromptWorkflows.WorkflowTemplate { content = template.content, variables = FlowLaunch.SharedVariables.Resolve(template.content, template.variables, document.SharedVariables) });
                    if (!ids.Add(template.id)) throw new ArgumentException("提示词标识重复：" + template.name);
                }
            }
        }
        internal void Save(WorkflowDocument document)
        {
            Validate(document);
            string current = File.Exists(UserPath) ? File.ReadAllText(UserPath, Encoding.UTF8) : null;
            if (!string.Equals(current, document.Revision, StringComparison.Ordinal)) throw new IOException("配置已在其他窗口中修改。请先保留编辑内容，再重新打开管理页，避免覆盖其他修改。");
            string data = Json().Serialize(new StoredWorkflowDocument { version = 2, workflows = document.Workflows, shared_variables = document.SharedVariables });
            Directory.CreateDirectory(Path.GetDirectoryName(UserPath));
            string temp = UserPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, data, new UTF8Encoding(false));
                if (File.Exists(UserPath)) File.Replace(temp, UserPath, UserPath + ".bak"); else File.Move(temp, UserPath);
                document.Revision = data;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
