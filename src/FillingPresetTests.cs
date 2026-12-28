using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FlowLaunch
{
    internal static class FillingPresetTests
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        private static int checks;
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target); }
        private static void Capture(Form form, string path)
        {
            form.Activate(); Application.DoEvents(); Thread.Sleep(150); Application.DoEvents();
            using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
            {
                using (Graphics g = Graphics.FromImage(bitmap)) g.CopyFromScreen(form.Location, Point.Empty, bitmap.Size);
                bitmap.Save(path);
            }
        }
        private static void StoreChecks(string root)
        {
            string path = Path.Combine(root, "persistent", "presets.json");
            var store = new FillingPresetStore(path);
            Check(store.List("THEMIS", "start").Count == 0 && !File.Exists(path), "Reading empty presets never creates a file");
            var input = new Dictionary<string, string> { { "任务", "中文\n引号\"和大括号 {{date}}" }, { "date", "old" }, { "clipboard", "old clipboard" } };
            var first = store.Save("THEMIS", "start", "  中文预设  ", input);
            input["任务"] = "changed";
            var reopened = new FillingPresetStore(path);
            var restored = reopened.List("themis", "start").Single();
            Check(restored.id == first.id && restored.name == "中文预设" && restored.values["任务"] == "中文\n引号\"和大括号 {{date}}", "Preset names and literal multiline input persist across store instances");
            Check(!restored.values.ContainsKey("date") && !restored.values.ContainsKey("clipboard"), "Built-in dynamic values are never persisted");
            restored.values["任务"] = "mutated";
            Check(store.List("THEMIS", "start").Single().values["任务"] != "mutated", "Returned records are detached copies");
            reopened.Save("THEMIS", "start", "第二条", new Dictionary<string, string> { { "任务", "two" } });
            Check(store.List("THEMIS", "start").Count == 2 && File.Exists(path + ".bak"), "Multiple named presets and backup persist");
            var updated = reopened.Update("THEMIS", "start", first.id, "新输入/新选择", new Dictionary<string, string> { { "新字段", "新值\n含换行" }, { "time", "old time" } });
            Check(updated.id == first.id && updated.created_at == first.created_at && updated.name == "新输入/新选择" && reopened.List("THEMIS", "start").Count == 2, "Update keeps record identity and creation time without adding a record");
            Check(updated.values.Count == 1 && updated.values["新字段"] == "新值\n含换行" && !updated.values.ContainsKey("任务"), "Update replaces inputs and excludes built-ins");
            Check(new FillingPresetStore(path).List("THEMIS", "start").Single(item => item.id == first.id).name == "新输入/新选择", "Updated name and values persist across store instances");
            string unchanged = File.ReadAllText(path); bool duplicate = false;
            try { store.Save("THEMIS", "start", "新输入/新选择", input); } catch (ArgumentException) { duplicate = true; }
            Check(duplicate && File.ReadAllText(path) == unchanged, "Duplicate names never overwrite saved presets");
            bool invalid = false; try { store.Save("THEMIS", "start", "\r\n", input); } catch (ArgumentException) { invalid = true; }
            Check(invalid && File.ReadAllText(path) == unchanged, "Invalid names do not modify persistence");
            var otherWorkflow = store.Save("AEGIS", "start", "中文预设", input);
            var otherTemplate = store.Save("THEMIS", "resume", "中文预设", input);
            Check(store.List("THEMIS", "start").Count == 2 && store.List("AEGIS", "start").Count == 1 && store.List("THEMIS", "resume").Count == 1, "Presets are isolated by workflow and stable template identity");
            Check(!store.Delete("THEMIS", "start", otherWorkflow.id), "Deletion cannot cross workflow boundaries");
            unchanged = File.ReadAllText(path); bool wrongScope = false;
            try { store.Update("THEMIS", "start", otherWorkflow.id, "不能跨范围更新", input); } catch (IOException) { wrongScope = true; }
            Check(wrongScope && File.ReadAllText(path) == unchanged, "Update cannot cross workflow or template boundaries");
            bool nameCollision = false;
            try { store.Update("THEMIS", "start", first.id, "第二条", input); } catch (ArgumentException) { nameCollision = true; }
            Check(nameCollision && File.ReadAllText(path) == unchanged, "Updating to another preset name cannot overwrite either record");
            Check(store.Delete("THEMIS", "start", first.id) && !store.Delete("THEMIS", "start", first.id), "Deleting a preset is persistent and safe to repeat");
            Check(reopened.List("THEMIS", "start").Count == 1 && reopened.List("THEMIS", "resume").Single().id == otherTemplate.id, "Deletion preserves other presets");
            unchanged = File.ReadAllText(path); bool missing = false;
            try { store.Update("THEMIS", "start", first.id, "不应重建", input); } catch (IOException) { missing = true; }
            Check(missing && File.ReadAllText(path) == unchanged, "Update never recreates an externally deleted record");
            Exception errorA = null, errorB = null;
            var a = new Thread(() => { try { store.Save("THEMIS", "start", "并发 A", input); } catch (Exception e) { errorA = e; } });
            var b = new Thread(() => { try { reopened.Save("THEMIS", "start", "并发 B", input); } catch (Exception e) { errorB = e; } });
            a.Start(); b.Start(); a.Join(); b.Join();
            Check(errorA == null && errorB == null && store.List("THEMIS", "start").Count == 3, "Concurrent windows merge new records without lost updates");
            string corruptPath = Path.Combine(root, "corrupt.json"); File.WriteAllText(corruptPath, "{ invalid JSON");
            var corrupt = new FillingPresetStore(corruptPath); bool protectedFile = false;
            try { corrupt.Save("THEMIS", "start", "不能覆盖", input); } catch (IOException) { protectedFile = true; }
            Check(protectedFile && File.ReadAllText(corruptPath) == "{ invalid JSON", "Unreadable preset files are preserved instead of reset");
        }
        private static PromptTemplate MarketTemplate()
        {
            return new PromptTemplate { Name = "启动数据集研究", SourceId = "stable-start", Content = "{{数据集}} / {{股票池}} / Delay {{Delay}} / {{地区}} / {{中性化方式}}\n{{补充要求}}\n{{date}}", Variables = new Dictionary<string, VariableDefinition> {
                { "地区", new VariableDefinition { type = "select", options = new[] { "USA", "EUR", "TWN" } } },
                { "股票池", new VariableDefinition { type = "select", options = new[] { "TOP3000", "TOP2500", "TOP500" }, depends_on = "地区", options_by_value = new Dictionary<string, string[]> {
                    { "USA", new[] { "TOP3000" } }, { "EUR", new[] { "TOP2500" } }, { "TWN", new[] { "TOP500" } }
                } } },
                { "Delay", new VariableDefinition { type = "select", options = new[] { "1", "0" }, @default = "1", depends_on = "地区", options_by_value = new Dictionary<string, string[]> {
                    { "USA", new[] { "1", "0" } }, { "EUR", new[] { "1", "0" } }, { "TWN", new[] { "1" } }
                } } },
                { "中性化方式", new VariableDefinition { type = "select", options = new[] { "INDUSTRY", "COUNTRY" } } }
            } };
        }
        private static void FormChecks(string root, string output)
        {
            var store = new FillingPresetStore(Path.Combine(root, "form-presets.json"));
            var europe = store.Save("THEMIS", "stable-start", "欧洲常用", new Dictionary<string, string> { { "股票池", "TOP2500" }, { "Delay", "0" }, { "地区", "EUR" }, { "中性化方式", "COUNTRY" }, { "数据集", "数据集甲" }, { "补充要求", "中文\n保留 {{date}} 与 \"引号\"" } });
            store.Save("THEMIS", "stable-start", "旧配置", new Dictionary<string, string> { { "地区", "TWN" }, { "股票池", "TOP2500" }, { "Delay", "0" }, { "中性化方式", "COUNTRY" }, { "旧变量", "应忽略" } });
            store.Save("AEGIS", "stable-start", "其他工作流", new Dictionary<string, string>());
            store.Save("THEMIS", "resume", "续接预设", new Dictionary<string, string> { { "研究ID", "研究 01" } });
            var market = MarketTemplate();
            using (PromptComposer form = new PromptComposer("THEMIS", new List<PromptTemplate> { market, new PromptTemplate { Name = "续接", SourceId = "resume", Content = "{{研究ID}}" } }, null, store))
            {
                form.Show(); Application.DoEvents();
                var choice = Field<FlowSelect>(form, "presetChoice");
                var inputs = Field<Dictionary<string, TextBox>>(form, "values");
                var selectors = Field<Dictionary<string, FlowSelect>>(form, "selectors");
                var preview = Field<TextBox>(form, "preview");
                var saveButton = Field<FlowButton>(form, "presetSave");
                var updateButton = Field<FlowButton>(form, "presetUpdate");
                Check(choice.Items.Cast<string>().SequenceEqual(new[] { "欧洲常用", "旧配置" }), "Form lists only presets for its workflow and template");
                Check(inputs["数据集"].Text == "" && choice.SelectedIndex == -1 && !updateButton.Enabled, "Opening does not apply a preset or enable update without a selection");
                string unchanged = File.ReadAllText(store.Path); bool noSelection = false, emptyName = false;
                try { form.UpdateFillingPreset(); } catch (ArgumentException) { noSelection = true; }
                try { form.SaveFillingPreset(); } catch (ArgumentException) { emptyName = true; }
                Check(noSelection && emptyName && File.ReadAllText(store.Path) == unchanged, "Unselected update and entirely empty save cannot change presets");
                preview.Text = "手动改写的预览"; choice.Text = "欧洲常用";
                Check(inputs["数据集"].Text == "数据集甲" && selectors["地区"].Text == "EUR" && selectors["股票池"].Text == "TOP2500" && selectors["Delay"].Text == "0", "Selecting a preset restores values regardless of field order");
                Check(selectors["中性化方式"].Text == "COUNTRY" && inputs["补充要求"].Text.Contains("{{date}}"), "Independent neutralization and literal free text are restored");
                Check(!preview.Text.Contains("手动改写") && preview.Text.Contains("数据集甲") && preview.Text.EndsWith(DateTime.Now.ToString("yyyy-MM-dd")), "Preset application regenerates preview and current built-ins");
                inputs["数据集"].Text = "更新数据"; inputs["补充要求"].Text = "补充\n说明";
                preview.Text += "\r\n本次手动预览"; string editedPreview = preview.Text;
                updateButton.PerformClick();
                var updated = store.List("THEMIS", "stable-start").Single(item => item.id == europe.id);
                Check(updated.name == "更新数据/TOP2500/0/EUR/COUNTRY/补充 说明" && updated.created_at == europe.created_at && store.List("THEMIS", "stable-start").Count == 2, "Update uses slash-separated input names while preserving identity and record count");
                Check(choice.Text == updated.name && updateButton.Enabled && preview.Text == editedPreview, "Update retains selection and does not reapply or change the current preview");
                Check(updated.values["补充要求"] == "补充\n说明" && !updated.values.ContainsKey("date"), "Name normalization does not alter multiline inputs or persist built-ins");
                Check(new FillingPresetStore(store.Path).List("THEMIS", "stable-start").Single(item => item.id == europe.id).values["数据集"] == "更新数据", "Updated inputs remain available after reopening storage");
                inputs["数据集"].Text = "另存数据"; saveButton.PerformClick();
                var saved = store.List("THEMIS", "stable-start").Single(item => item.name == choice.Text);
                Check(saved.id != europe.id && saved.name == "另存数据/TOP2500/0/EUR/COUNTRY/补充 说明" && store.List("THEMIS", "stable-start").Count == 3, "Save button directly creates a separately named record from current inputs");
                unchanged = File.ReadAllText(store.Path); saveButton.PerformClick();
                Check(store.List("THEMIS", "stable-start").Count == 3 && File.ReadAllText(store.Path) == unchanged && Field<Label>(form, "status").Text.Contains("相同名称"), "Duplicate generated names prompt update without overwriting records");
                inputs["数据集"].Text = "再次更新"; updateButton.PerformClick();
                Check(store.List("THEMIS", "stable-start").Single(item => item.id == saved.id).values["数据集"] == "再次更新" && store.List("THEMIS", "stable-start").Count == 3, "Repeated update changes the selected record without creating another preset");
                string before = preview.Text;
                Check(form.DeleteFillingPreset(saved.id) && preview.Text == before && inputs["数据集"].Text == "再次更新" && !updateButton.Enabled, "Deleting a preset preserves current values and disables update");
                choice.Text = "旧配置";
                Check(selectors["地区"].Text == "TWN" && selectors["股票池"].Text == "" && selectors["Delay"].Text == "1", "Stale preset respects current universe constraints and Delay default");
                Check(selectors["中性化方式"].Text == "COUNTRY" && inputs["数据集"].Text == "", "Missing inputs reset without mixing in previous preset values");
                Check(Field<Label>(form, "status").Text.Contains("当前选项调整"), "Adjusted values are explained in form status");
                var list = Field<ListBox>(form, "list"); list.SelectedIndex = 1;
                Check(choice.Items.Cast<string>().SequenceEqual(new[] { "续接预设" }) && !updateButton.Enabled, "Template switching changes preset scope and clears update selection");
                choice.Text = "续接预设";
                Check(inputs["研究ID"].Text == "研究 01", "Resume template restores its own preset");
                list.SelectedIndex = 0; choice.Text = updated.name;
                Capture(form, Path.Combine(output, "workflow-presets.png"));
                choice.DroppedDown = true; Application.DoEvents();
                Capture(form, Path.Combine(output, "workflow-presets-open.png")); choice.DroppedDown = false;
                form.Size = form.MinimumSize; form.PerformLayout(); Application.DoEvents();
                var deleteButton = Field<FlowButton>(form, "presetDelete"); var card = Field<FlowCard>(form, "taskCard");
                Check(card.ClientRectangle.Contains(choice.Bounds) && !choice.Bounds.IntersectsWith(saveButton.Bounds) && !saveButton.Bounds.IntersectsWith(updateButton.Bounds) && !updateButton.Bounds.IntersectsWith(deleteButton.Bounds) && choice.Top >= FlowTheme.P(12) && choice.Bottom <= FlowTheme.P(58) && choice.Left >= FlowTheme.P(180) && Field<Panel>(form, "fields").Top >= choice.Bottom, "Preset toolbar fits beside the title and above inputs at minimum width");
                Capture(form, Path.Combine(output, "workflow-presets-small.png"));
                store.Delete("THEMIS", "stable-start", europe.id); updateButton.PerformClick();
                Check(!choice.Items.Cast<string>().Contains(updated.name) && inputs["数据集"].Text == "更新数据" && !updateButton.Enabled, "Updating an externally deleted preset refreshes the list and preserves typed values");
                Check(store.List("THEMIS", "stable-start").All(item => item.id != europe.id), "Updating a deleted selection never recreates it");
            }
            var renamed = MarketTemplate(); renamed.Name = "改名后的提示词";
            using (PromptComposer reopened = new PromptComposer("THEMIS", new List<PromptTemplate> { renamed }, null, new FillingPresetStore(store.Path)))
            {
                Check(Field<FlowSelect>(reopened, "presetChoice").Items.Count == 1, "Presets survive reopening and template renaming by stable ID");
                var inputs = Field<Dictionary<string, TextBox>>(reopened, "values");
                inputs["数据集"].Text = new string('长', 100); inputs["补充要求"].Text = "  第二行\n第三行  ";
                var longName = reopened.SaveFillingPreset();
                Check(longName.name == new string('长', 100) + "/第二行 第三行", "Generated names preserve long inputs, skip empty fields, and normalize whitespace");
            }
            using (PromptComposer empty = new PromptComposer("THEMIS", new List<PromptTemplate>(), null, store))
            {
                Check(!Field<FlowButton>(empty, "presetSave").Enabled && !Field<FlowButton>(empty, "presetUpdate").Enabled && !Field<FlowButton>(empty, "presetDelete").Enabled, "Empty template lists disable all preset actions");
            }
        }
        [STAThread]
        private static int Main(string[] args)
        {
            System.Windows.Forms.Application.SetUnhandledExceptionMode(System.Windows.Forms.UnhandledExceptionMode.ThrowException);
            try
            {
                SetProcessDPIAware(); Application.EnableVisualStyles();
                string root = Path.Combine(args[0], "preset-fixtures-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
                StoreChecks(root); FormChecks(root, args[0]);
                Console.WriteLine("PASS: " + checks + " preset checks; all persistence used isolated fixtures; no Agent delivery or clipboard writes."); return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
