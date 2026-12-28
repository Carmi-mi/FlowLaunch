using System;
using System.Collections.Generic;
using System.Linq;

namespace BrainResearchDock
{
    internal static class SharedVariables
    {
        private static bool Same(VariableDefinition left, VariableDefinition right)
        {
            if (left == null || right == null || left.IsSelect != right.IsSelect || left.@default != right.@default || left.optional != right.optional || left.depends_on != right.depends_on ||
                !(left.options ?? new string[0]).SequenceEqual(right.options ?? new string[0])) return false;
            var a = left.options_by_value; var b = right.options_by_value;
            if (a == null || b == null) return a == b;
            return a.Count == b.Count && a.All(pair => b.ContainsKey(pair.Key) && pair.Value != null && b[pair.Key] != null && pair.Value.SequenceEqual(b[pair.Key]));
        }
        internal static Dictionary<string, VariableDefinition> ImportLegacy(IEnumerable<PromptWorkflows.WorkflowDefinition> workflows)
        {
            var result = new Dictionary<string, VariableDefinition>();
            var candidates = workflows.SelectMany(workflow => workflow.templates ?? new PromptWorkflows.WorkflowTemplate[0])
                .SelectMany(template => (template.variables ?? new Dictionary<string, VariableDefinition>()).Where(pair => VariableDefinition.Names(template.content).Contains(pair.Key) && pair.Value != null && pair.Value.IsSelect));
            foreach (var group in candidates.GroupBy(pair => pair.Key))
            {
                var first = group.First().Value;
                if (group.All(pair => Same(first, pair.Value))) { result[group.Key] = first.Clone(); result[group.Key].type = "select"; }
            }
            foreach (string name in result.Keys.ToArray())
            {
                var value = result[name]; VariableDefinition parent;
                if (value.depends_on != null && (!result.TryGetValue(value.depends_on, out parent) || parent.depends_on != null)) result.Remove(name);
            }
            Validate(result);
            foreach (var workflow in workflows)
                foreach (var template in workflow.templates ?? new PromptWorkflows.WorkflowTemplate[0])
                    if (template.variables != null) template.variables = template.variables.Where(pair => !result.ContainsKey(pair.Key) || !Same(pair.Value, result[pair.Key])).ToDictionary(pair => pair.Key, pair => pair.Value);
            return result;
        }
        internal static void Validate(Dictionary<string, VariableDefinition> definitions)
        {
            if (definitions == null) throw new ArgumentException("缺少共享变量定义。");
            foreach (var pair in definitions)
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key != pair.Key.Trim() || pair.Key.IndexOfAny(new[] { '{', '}', '\r', '\n', '\0' }) >= 0 ||
                    pair.Key == "date" || pair.Key == "time" || pair.Key == "clipboard" || pair.Value == null || !pair.Value.IsSelect)
                    throw new ArgumentException("共享变量必须是有合法名称的下拉变量：" + pair.Key);
            VariableDefinition.Validate(new PromptWorkflows.WorkflowTemplate { content = string.Join("\n", definitions.Keys.Select(name => "{{" + name + "}}")), variables = definitions });
        }
        internal static Dictionary<string, VariableDefinition> Resolve(string content, Dictionary<string, VariableDefinition> local, Dictionary<string, VariableDefinition> shared)
        {
            var names = VariableDefinition.Names(content);
            var result = new Dictionary<string, VariableDefinition>();
            var inherited = new HashSet<string>();
            foreach (var pair in local ?? new Dictionary<string, VariableDefinition>())
                if (!names.Contains(pair.Key) || pair.Value == null) throw new ArgumentException("变量定义不在提示词正文中：" + pair.Key);
            foreach (string name in names)
            {
                VariableDefinition definition;
                if (local != null && local.TryGetValue(name, out definition)) result[name] = definition.Clone();
                else if (shared != null && shared.TryGetValue(name, out definition)) { result[name] = definition.Clone(); inherited.Add(name); }
            }
            foreach (string name in inherited)
            {
                var definition = result[name]; VariableDefinition parent;
                if (definition.depends_on == null) continue;
                if (!result.TryGetValue(definition.depends_on, out parent) || !parent.IsSelect)
                {
                    definition.depends_on = null; definition.options_by_value = null;
                }
                else if (parent.options != null && definition.options_by_value != null)
                {
                    if (parent.options.Any(option => !definition.options_by_value.ContainsKey(option))) throw new ArgumentException("共享变量“" + name + "”不支持当前上级选项，请为本模板自定义该变量。");
                    definition.options_by_value = parent.options.ToDictionary(option => option, option => definition.options_by_value[option].ToArray());
                    definition.options = definition.options_by_value.Values.SelectMany(options => options).Distinct().ToArray();
                    if (definition.@default != null && !definition.options.Contains(definition.@default)) definition.@default = null;
                }
            }
            return result;
        }
    }
}
