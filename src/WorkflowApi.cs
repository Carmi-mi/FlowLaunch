using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace BrainResearchDock
{
    internal static class WorkflowApi
    {
        internal sealed class Request
        {
            public string action { get; set; }
            public string workflow { get; set; }
            public string template_id { get; set; }
            public string if_revision { get; set; }
            public PromptWorkflows.WorkflowDefinition data { get; set; }
            public PromptWorkflows.WorkflowTemplate template { get; set; }
            public string variable { get; set; }
            public VariableDefinition definition { get; set; }
        }
        private static string Revision(WorkflowStore store, WorkflowDocument doc)
        {
            using (SHA256 hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(doc.Revision ?? File.ReadAllText(store.BundledPath, Encoding.UTF8)))).Replace("-", "").ToLowerInvariant();
        }
        internal static object Execute(WorkflowStore store, Request request)
        {
            if (request == null) throw new ArgumentException("缺少 JSON 请求。");
            var doc = store.Edit(); string revision = Revision(store, doc);
            if (request.if_revision != null && request.if_revision != revision) throw new IOException("revision_conflict: 配置已修改，请重新读取后再提交。");
            var workflow = doc.Workflows.FirstOrDefault(w => string.Equals(w.name, request.workflow, StringComparison.OrdinalIgnoreCase));
            object result = null; bool write = false;
            switch (request.action)
            {
                case "schema": result = new { actions = new[] { "workflow.list", "workflow.get", "workflow.upsert", "workflow.delete", "template.list", "template.get", "template.resolve", "template.upsert", "template.delete", "variable.list", "variable.get", "variable.upsert", "variable.delete", "cleanup" }, variable_types = new[] { "text", "select" }, optional_variables = true, workflow_directory_optional = true, select_dependency_fields = new[] { "depends_on", "options_by_value" }, shared_variables = true, config = store.UserPath }; break;
                case "variable.list": result = doc.SharedVariables; break;
                case "variable.get":
                    if (request.variable == null || !doc.SharedVariables.ContainsKey(request.variable)) throw new ArgumentException("variable_not_found");
                    result = doc.SharedVariables[request.variable]; break;
                case "variable.upsert":
                    if (string.IsNullOrWhiteSpace(request.variable) || request.definition == null) throw new ArgumentException("缺少 variable 或 definition。");
                    doc.SharedVariables[request.variable] = request.definition.Clone(); result = doc.SharedVariables[request.variable]; write = true; break;
                case "variable.delete":
                    if (request.variable == null || !doc.SharedVariables.ContainsKey(request.variable)) throw new ArgumentException("variable_not_found");
                    if (doc.SharedVariables.Any(pair => pair.Value.depends_on == request.variable) || doc.Workflows.SelectMany(item => item.templates).Any(item => VariableDefinition.Names(item.content).Contains(request.variable) && (item.variables == null || !item.variables.ContainsKey(request.variable)))) throw new ArgumentException("shared_variable_in_use: 仍有模板或其他共享变量使用该规则。");
                    doc.SharedVariables.Remove(request.variable); result = new { deleted = request.variable }; write = true; break;
                case "workflow.list": result = doc.Workflows; break;
                case "workflow.get": if (workflow == null) throw new ArgumentException("workflow_not_found"); result = workflow; break;
                case "workflow.upsert":
                    if (request.data == null) throw new ArgumentException("缺少 data（name；directory 选填）。");
                    if (workflow == null)
                    {
                        workflow = new PromptWorkflows.WorkflowDefinition { name = request.data.name ?? request.workflow, directory = request.data.directory ?? "", include_promptdock = false, templates = new PromptWorkflows.WorkflowTemplate[0] }; doc.Workflows.Add(workflow);
                    }
                    else { if (request.data.name != null) workflow.name = request.data.name; if (request.data.directory != null) workflow.directory = request.data.directory; }
                    result = workflow; write = true; break;
                case "workflow.delete":
                    if (workflow == null) throw new ArgumentException("workflow_not_found"); doc.Workflows.Remove(workflow); result = new { deleted = request.workflow }; write = true; break;
                case "template.list": if (workflow == null) throw new ArgumentException("workflow_not_found"); result = workflow.templates; break;
                case "template.get":
                    if (workflow == null) throw new ArgumentException("workflow_not_found"); result = workflow.templates.FirstOrDefault(t => t.id == request.template_id); if (result == null) throw new ArgumentException("template_not_found"); break;
                case "template.resolve":
                    if (workflow == null) throw new ArgumentException("workflow_not_found");
                    var resolvedTemplate = workflow.templates.FirstOrDefault(item => item.id == request.template_id);
                    if (resolvedTemplate == null) throw new ArgumentException("template_not_found");
                    result = new PromptWorkflows.WorkflowTemplate { id = resolvedTemplate.id, name = resolvedTemplate.name, content = resolvedTemplate.content, variables = SharedVariables.Resolve(resolvedTemplate.content, resolvedTemplate.variables, doc.SharedVariables) }; break;
                case "template.upsert":
                    if (workflow == null) throw new ArgumentException("workflow_not_found");
                    var input = request.template; if (input == null) throw new ArgumentException("缺少 template。");
                    string id = input.id ?? request.template_id;
                    var template = id == null ? null : workflow.templates.FirstOrDefault(t => t.id == id);
                    if (template == null)
                    {
                        template = new PromptWorkflows.WorkflowTemplate { id = id ?? Guid.NewGuid().ToString("N") };
                        workflow.templates = workflow.templates.Concat(new[] { template }).ToArray();
                    }
                    if (input.name != null) template.name = input.name;
                    if (input.content != null) template.content = input.content;
                    if (input.variables != null) template.variables = input.variables;
                    result = template; write = true; break;
                case "template.delete":
                    if (workflow == null) throw new ArgumentException("workflow_not_found");
                    if (!workflow.templates.Any(t => t.id == request.template_id)) throw new ArgumentException("template_not_found");
                    workflow.templates = workflow.templates.Where(t => t.id != request.template_id).ToArray(); result = new { deleted = request.template_id }; write = true; break;
                case "cleanup": result = new { workflows = doc.Workflows.Count, templates = doc.Workflows.Sum(w => w.templates.Length) }; write = true; break;
                default: throw new ArgumentException("unknown_action: 请调用 schema 查询接口。");
            }
            if (write) store.Save(doc);
            return new { ok = true, result = result, revision = Revision(store, doc) };
        }
        internal static int Run(string requestPath, string responsePath)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }; object response; int exit;
            try { response = Execute(WorkflowStore.Default, json.Deserialize<Request>(File.ReadAllText(requestPath, Encoding.UTF8))); exit = 0; }
            catch (Exception e) { response = new { ok = false, error = e.Message }; exit = 1; }
            try { Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(responsePath))); File.WriteAllText(responsePath, json.Serialize(response), new UTF8Encoding(false)); return exit; }
            catch { return 2; }
        }
    }
}
