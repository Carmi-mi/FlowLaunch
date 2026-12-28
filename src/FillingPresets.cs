using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace BrainResearchDock
{
    internal sealed class FillingPreset
    {
        public string id { get; set; }
        public string workflow { get; set; }
        public string template_id { get; set; }
        public string name { get; set; }
        public Dictionary<string, string> values { get; set; }
        public string created_at { get; set; }
        public override string ToString() { return name; }
    }

    internal sealed class FillingPresetDocument
    {
        public int version { get; set; }
        public List<FillingPreset> presets { get; set; }
    }

    internal sealed class FillingPresetStore
    {
        internal readonly string Path;
        internal FillingPresetStore(string path) { Path = System.IO.Path.GetFullPath(path); }
        internal static FillingPresetStore Default
        {
            get { return new FillingPresetStore(System.IO.Path.Combine(JanusProfile.DataDirectory, "filling-presets.json")); }
        }
        private static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }; }
        internal static string ValidName(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0) throw new ArgumentException("预设名称不能为空或包含换行。");
            return name;
        }
        private static bool InScope(FillingPreset preset, string workflow, string template)
        {
            return string.Equals(preset.workflow, workflow, StringComparison.OrdinalIgnoreCase) && preset.template_id == template;
        }
        private static FillingPreset Copy(FillingPreset preset)
        {
            return new FillingPreset { id = preset.id, workflow = preset.workflow, template_id = preset.template_id, name = preset.name, created_at = preset.created_at, values = new Dictionary<string, string>(preset.values) };
        }
        private T Locked<T>(Func<T> action)
        {
            using (Mutex mutex = new Mutex(false, JanusProfile.PresetMutexName))
            {
                bool taken = false;
                try
                {
                    try { taken = mutex.WaitOne(TimeSpan.FromSeconds(5)); } catch (AbandonedMutexException) { taken = true; }
                    if (!taken) throw new IOException("预设正在其他窗口中保存，请稍后重试。");
                    return action();
                }
                finally { if (taken) mutex.ReleaseMutex(); }
            }
        }
        private FillingPresetDocument Read()
        {
            if (!File.Exists(Path)) return new FillingPresetDocument { version = 1, presets = new List<FillingPreset>() };
            FillingPresetDocument document;
            try { document = Json().Deserialize<FillingPresetDocument>(File.ReadAllText(Path, Encoding.UTF8)); }
            catch (ArgumentException e) { throw new IOException("预设文件无法读取，原文件已保留。", e); }
            catch (InvalidOperationException e) { throw new IOException("预设文件无法读取，原文件已保留。", e); }
            if (document == null || document.version != 1 || document.presets == null) throw new IOException("预设文件版本或格式不受支持，原文件已保留。");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var preset in document.presets)
            {
                if (preset == null || string.IsNullOrWhiteSpace(preset.id) || !ids.Add(preset.id) || string.IsNullOrWhiteSpace(preset.workflow) || string.IsNullOrWhiteSpace(preset.template_id) ||
                    string.IsNullOrWhiteSpace(preset.name) || preset.values == null || preset.values.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null))
                    throw new IOException("预设文件包含无效记录，原文件已保留。");
            }
            return document;
        }
        private void Write(FillingPresetDocument document)
        {
            string json = Json().Serialize(document);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            string temporary = Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, json, new UTF8Encoding(false));
                if (File.Exists(Path)) File.Replace(temporary, Path, Path + ".bak"); else File.Move(temporary, Path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        internal List<FillingPreset> List(string workflow, string template)
        {
            return Locked(() => Read().presets.Where(preset => InScope(preset, workflow, template)).Select(Copy).ToList());
        }
        internal FillingPreset Save(string workflow, string template, string name, IDictionary<string, string> values)
        {
            name = ValidName(name);
            if (string.IsNullOrWhiteSpace(workflow) || string.IsNullOrWhiteSpace(template) || values == null || values.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null)) throw new ArgumentException("缺少有效的提示词或填写内容。");
            return Locked(() =>
            {
                var document = Read();
                if (document.presets.Any(preset => InScope(preset, workflow, template) && string.Equals(preset.name, name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("已有相同名称的预设，请选择后点击“更新预设”。");
                var record = new FillingPreset { id = Guid.NewGuid().ToString("N"), workflow = workflow, template_id = template, name = name,
                    values = values.Where(pair => pair.Key != "date" && pair.Key != "time" && pair.Key != "clipboard").ToDictionary(pair => pair.Key, pair => pair.Value), created_at = DateTime.UtcNow.ToString("o") };
                document.presets.Add(record); Write(document); return Copy(record);
            });
        }
        internal FillingPreset Update(string workflow, string template, string id, string name, IDictionary<string, string> values)
        {
            name = ValidName(name);
            if (string.IsNullOrWhiteSpace(workflow) || string.IsNullOrWhiteSpace(template) || string.IsNullOrWhiteSpace(id) || values == null || values.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null)) throw new ArgumentException("缺少有效的预设或填写内容。");
            return Locked(() =>
            {
                var document = Read();
                var record = document.presets.FirstOrDefault(preset => InScope(preset, workflow, template) && preset.id == id);
                if (record == null) throw new IOException("预设已不存在，请重新选择。");
                if (document.presets.Any(preset => InScope(preset, workflow, template) && preset.id != id && string.Equals(preset.name, name, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("已有相同名称的其他预设，请选择对应预设更新。");
                record.name = name;
                record.values = values.Where(pair => pair.Key != "date" && pair.Key != "time" && pair.Key != "clipboard").ToDictionary(pair => pair.Key, pair => pair.Value);
                Write(document); return Copy(record);
            });
        }
        internal bool Delete(string workflow, string template, string id)
        {
            return Locked(() =>
            {
                var document = Read();
                int removed = document.presets.RemoveAll(preset => InScope(preset, workflow, template) && preset.id == id);
                if (removed > 0) Write(document);
                return removed > 0;
            });
        }
    }

}
