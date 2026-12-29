using System;
using System.Collections;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class CaptureScreenshots
{
    private static Assembly app;
    private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
    private static Type Type(string name) { return app.GetType("FlowLaunch." + name, true); }
    private static object Create(string name, params object[] args) { return Activator.CreateInstance(Type(name), Instance, null, args, CultureInfo.InvariantCulture); }
    private static object Call(object target, string name, params object[] args) { return target.GetType().GetMethod(name, Instance).Invoke(target, args); }
    private static object Field(object target, string name) { return target.GetType().GetField(name, Instance).GetValue(target); }
    private static TextBox FindInput(Control root,string name) {
        foreach(Control c in root.Controls){var text=c as TextBox;if(text!=null && text.AccessibleName==name)return text;var found=FindInput(c,name);if(found!=null)return found;}
        return null;
    }
    private static void Capture(Form window, string path)
    {
        window.Opacity = 0; window.Show(); window.PerformLayout(); Application.DoEvents();
        using (var warm = new Bitmap(window.Width, window.Height)) window.DrawToBitmap(warm, new Rectangle(Point.Empty, warm.Size));
        // Capture the settled 220ms progress transition, not an intermediate frame.
        for (int tick = 0; tick < 24; tick++) { Application.DoEvents(); Thread.Sleep(15); }
        using (var image = new Bitmap(window.Width, window.Height, PixelFormat.Format32bppArgb))
        {
            window.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
            // DrawToBitmap traverses overlapping siblings in reverse z-order.
            // Render the frontmost settings control last, using its actual bounds.
            var settings = Field(window, "settings") as Control;
            if (settings != null && settings.Visible && window.Controls.GetChildIndex(settings) == 0)
                settings.DrawToBitmap(image, settings.Bounds);
            var inline = Field(window, "inlineHost") as Control;
            if (inline != null && inline.Visible && window.Controls.GetChildIndex(inline) == 0)
                inline.DrawToBitmap(image, inline.Bounds);
            image.Save(path, ImageFormat.Png);
            Console.WriteLine(Path.GetFileName(path) + ": " + image.Width + "x" + image.Height);
        }
    }
    [STAThread] private static int Main(string[] args)
    {
        try
        {
            SetProcessDPIAware(); Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            app = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            string output = Path.GetFullPath(args[1]), fixture = Path.GetFullPath(args[2]);
            Directory.CreateDirectory(output); Directory.CreateDirectory(fixture);
            string package = Path.GetDirectoryName(app.Location);
            var store = Create("WorkflowStore", Path.Combine(fixture, "workflows.json"), Path.Combine(package, "workflows.json"), package);
            object workflows = Call(store, "Load");
            var writing = (IList)Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(Type("PromptTemplate")));
            foreach (object template in (IEnumerable)Call(store, "Templates", workflows))
                if (Array.IndexOf((string[])Field(template, "Tags"), "WRITING") >= 0) writing.Add(template);
            string variants=Path.Combine(output,"variants");Directory.CreateDirectory(variants);
            var mark=Type("FlowTheme").GetMethod("LoadCrest",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
            using (var sphere = (Form)Create("DockSphere", mark, Path.Combine(fixture,"sphere-position.txt")))
            using (var wheel = (Form)Create("WorkflowWheel", new[] { "WRITING", "CODING" }, sphere))
            using (var frame = (Bitmap)Call(wheel, "RenderFrame"))
            {
                using(var floating=(Bitmap)Call(sphere,"RenderFrame"))floating.Save(Path.Combine(variants,"00-floating-launcher.png"),ImageFormat.Png);
                using(var eight=(Form)Create("WorkflowWheel",new[]{"数据集研究","Alpha 优化","结果复核","接力续跑","代码任务","内容整理","日常写作","资料归档"},sphere))
                using(var eightFrame=(Bitmap)Call(eight,"RenderFrame"))eightFrame.Save(Path.Combine(variants,"workflow-wheel-eight.png"),ImageFormat.Png);
                frame.Save(Path.Combine(output, "01-workflow-wheel.png"), ImageFormat.Png);
                Console.WriteLine("01-workflow-wheel.png: " + frame.Width + "x" + frame.Height);
            }
            var presets = Create("FillingPresetStore", Path.Combine(fixture, "filling-presets.json"));
            using (var composer = (Form)Create("PromptComposer", "WRITING", writing, "", presets, store))
            {
                float scale=(float)Type("FlowTheme").GetField("Scale",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                composer.Size=new Size((int)(1280*scale),(int)(820*scale));
                var values=(System.Collections.Generic.Dictionary<string,TextBox>)Field(composer,"values");
                values["整理要求"].Text="提炼重点，按主题整理，并列出后续行动。";
                values["输入内容"].Text="本周完成了界面改版与功能核验。下一步更新使用说明，准备发布。";
                ((Control)Field(composer,"deliveryClient")).GetType().GetProperty("SelectedIndex",Instance).SetValue(Field(composer,"deliveryClient"),2,null);
                ((Label)Field(composer, "status")).Text = "";
                Capture(composer, Path.Combine(output, "02-prompt-editor.png"));
                Size normal=composer.Size;composer.Size=composer.MinimumSize;
                Capture(composer,Path.Combine(variants,"prompt-editor-minimum.png"));composer.Size=normal;
                Call(composer,"EditPreview");Capture(composer,Path.Combine(variants,"04-preview-expanded.png"));Call(composer,"CloseInlinePage",DialogResult.Cancel);
                ((Button)Field(composer,"clientSettings")).PerformClick();Capture(composer,Path.Combine(variants,"05-client-settings.png"));Call(composer,"CloseInlinePage",DialogResult.Cancel);
                Call(values["整理要求"].Parent,"ExpandEditor");Capture(composer,Path.Combine(variants,"06-parameter-expanded.png"));Call(composer,"CloseInlinePage",DialogResult.Cancel);
                Call(composer,"ToggleSettings");
                var settings=(Control)Field(composer,"settings");Console.WriteLine("Sidebar settings: "+settings.Bounds+" visible="+settings.Visible+" z="+composer.Controls.GetChildIndex(settings));
                Capture(composer,Path.Combine(variants,"07-sidebar-settings.png"));Call(composer,"ToggleSettings");
                IntPtr originalWindow = composer.Handle;
                Call(composer, "ManageLibrary");
                var manager = (Form)Field(composer, "managementView");
                if (manager == null || manager.TopLevel || composer.Handle != originalWindow || ((TextBox)Field(manager, "directory")).Text != "")
                    throw new Exception("Screenshot must show same-window management and an optional empty working directory.");
                Capture(composer, Path.Combine(output, "03-template-manager.png"));
                ((Button)Field(manager,"variableSettings")).PerformClick();Capture(composer,Path.Combine(variants,"08-variable-settings.png"));
                var variablePage=(Form)composer.GetType().GetProperty("ActiveInlinePage",Instance).GetValue(composer,null);
                var options=FindInput(variablePage,"可选值");if(options!=null){Call(options.Parent,"ExpandEditor");Capture(composer,Path.Combine(variants,"09-nested-options.png"));Call(composer,"CloseInlinePage",DialogResult.Cancel);}
                Call(composer,"CloseInlinePage",DialogResult.Cancel);
                composer.Size=composer.MinimumSize;Capture(composer,Path.Combine(variants,"template-manager-minimum.png"));
            }
            Console.WriteLine("PASS: captured actual packaged UI with generic examples and isolated files; no desktop capture or prompt delivery.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
