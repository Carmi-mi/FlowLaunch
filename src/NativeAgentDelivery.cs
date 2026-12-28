using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BrainResearchDock
{
    internal sealed class DeliveryException : Exception
    {
        internal readonly bool OutputMayHaveStarted;
        internal DeliveryException(string message, bool started) : base(message) { OutputMayHaveStarted = started; }
    }

    // Uses the same clipboard + checked SendInput sequence as PromptDock's Windows path.
    // Clipboard payloads are materialized as bytes, never retained as delayed OLE objects.
    internal static class AgentDelivery
    {
        [StructLayout(LayoutKind.Sequential)] internal struct POINT { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct RECT { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct GUIINFO
        {
            internal int Size, Flags;
            internal IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            internal RECT CaretRect;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct KEYBOARD
        {
            internal ushort Key, Scan;
            internal uint Flags, Time;
            internal UIntPtr Extra;
        }
        [StructLayout(LayoutKind.Explicit, Size = 32)] internal struct INPUTUNION
        {
            [FieldOffset(0)] internal KEYBOARD Keyboard;
        }
        [StructLayout(LayoutKind.Sequential)] internal struct INPUT
        {
            internal uint Type;
            internal INPUTUNION Data;
        }

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUIINFO info);
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
        private static bool outputBusy;
        internal static bool BeginOutput() { if(outputBusy)return false;outputBusy=true;return true; }
        internal static void EndOutput() { outputBusy=false; }
        internal static void EnsureNotCancelled(Form owner) { Cancelled(owner); }

        private static bool Down(int key) { return GetAsyncKeyState(key) < 0; }
        private static void Cancelled(Form owner)
        {
            if (owner.IsDisposed || Down(0x1B)) throw new InvalidOperationException("已取消，填写内容已保留。");
        }
        private static async Task ReleaseModifiers(Form owner)
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            while (Down(0x10) || Down(0x11) || Down(0x12) || Down(0x5B) || Down(0x5C) || Down(0x0D))
            {
                Cancelled(owner);
                if (elapsed.ElapsedMilliseconds > 1500) throw new InvalidOperationException("请松开快捷键后重试。");
                await Task.Delay(10);
            }
        }
        private static uint TargetPid(IntPtr root)
        {
            uint pid; GetWindowThreadProcessId(root, out pid);
            if (root == IntPtr.Zero || pid == 0 || pid == (uint)Process.GetCurrentProcess().Id || !IsWindow(root) || !IsWindowVisible(root))
                throw new InvalidOperationException("请选择其他应用的输入框。");
            return pid;
        }
        private static void Check(IntPtr root, uint expected, IntPtr focus)
        {
            uint pid; GetWindowThreadProcessId(root, out pid);
            if (!IsWindow(root) || pid != expected || GetForegroundWindow() != root)
                throw new InvalidOperationException("目标窗口或前台焦点已变化，已停止输出。");
            if (focus != IntPtr.Zero && Focus(root) != focus)
                throw new InvalidOperationException("目标输入焦点已变化，已停止输出。");
        }
        private static IntPtr Focus(IntPtr root)
        {
            uint pid; uint thread = GetWindowThreadProcessId(root, out pid);
            GUIINFO info = new GUIINFO { Size = Marshal.SizeOf(typeof(GUIINFO)) };
            if (!GetGUIThreadInfo(thread, ref info)) throw new InvalidOperationException("无法确认目标输入焦点，请重新选择。");
            return info.Focus;
        }
        private static void CheckSecure(IntPtr root, IntPtr focus)
        {
            StringBuilder name = new StringBuilder(256);
            GetClassName(focus, name, name.Capacity);
            string cls = name.ToString().ToLowerInvariant();
            if (cls.Contains("password") || ((cls.Contains("edit") || cls.Contains("input")) && (GetWindowLongPtr(focus, -16).ToInt64() & 0x20) != 0))
                throw new InvalidOperationException("当前焦点是密码输入框，已停止输出。");
            try
            {
                var element = System.Windows.Automation.AutomationElement.FocusedElement;
                if (element != null && element.Current.IsPassword) throw new InvalidOperationException("当前焦点是密码输入框，已停止输出。");
            }
            catch (System.Windows.Automation.ElementNotAvailableException) { }
            catch (COMException) { }
        }
        internal static INPUT Key(ushort key, bool up)
        {
            return new INPUT { Type = 1, Data = new INPUTUNION { Keyboard = new KEYBOARD { Key = key, Flags = up ? 2u : 0u } } };
        }
        internal static INPUT[] Chord(string combo)
        {
            ushort key; ushort[] modifiers;
            switch (combo)
            {
                case "Ctrl+V": key = 0x56; modifiers = new ushort[] { 0x11 }; break;
                case "Ctrl+Shift+V": key = 0x56; modifiers = new ushort[] { 0x11, 0x10 }; break;
                case "Shift+Insert": key = 0x2D; modifiers = new ushort[] { 0x10 }; break;
                case "Enter": key = 0x0D; modifiers = new ushort[0]; break;
                case "Ctrl+Enter": key = 0x0D; modifiers = new ushort[] { 0x11 }; break;
                case "Shift+Enter": key = 0x0D; modifiers = new ushort[] { 0x10 }; break;
                case "Alt+Enter": key = 0x0D; modifiers = new ushort[] { 0x12 }; break;
                default: throw new ArgumentException("不支持的按键组合。");
            }
            List<INPUT> events = new List<INPUT>();
            foreach (ushort modifier in modifiers) events.Add(Key(modifier, false));
            events.Add(Key(key, false)); events.Add(Key(key, true));
            for (int i = modifiers.Length - 1; i >= 0; i--) events.Add(Key(modifiers[i], true));
            return events.ToArray();
        }
        private static void SendChord(string combo)
        {
            INPUT[] events = Chord(combo);
            SendEvents(events);
        }
        private static void SendEvents(INPUT[] events)
        {
            if (SendInput((uint)events.Length, events, Marshal.SizeOf(typeof(INPUT))) == events.Length) return;
            int error = Marshal.GetLastWin32Error();
            List<INPUT> releases = new List<INPUT>();
            foreach (INPUT input in events) if (input.Data.Keyboard.Flags == 2) releases.Add(input);
            SendInput((uint)releases.Count, releases.ToArray(), Marshal.SizeOf(typeof(INPUT)));
            throw new InvalidOperationException("Windows 未完整接受按键（错误 " + error + "，请检查目标是否以管理员权限运行）；未重复投递。");
        }

        internal static INPUT[] NavigationChord(string combo)
        {
            if(string.IsNullOrWhiteSpace(combo))throw new ArgumentException("快捷键不能为空。");
            string[] parts=combo.Split('+');var modifiers=new List<ushort>();
            foreach(string part in parts.Take(parts.Length-1)) {
                ushort modifier=part=="Ctrl"?(ushort)0x11:part=="Shift"?(ushort)0x10:part=="Alt"?(ushort)0x12:(ushort)0;
                if(modifier==0 || modifiers.Contains(modifier))throw new ArgumentException("快捷键修饰键不正确："+combo);
                modifiers.Add(modifier);
            }
            string last=parts[parts.Length-1];ushort key=0;
            if(last.Length==1 && ((last[0]>='A' && last[0]<='Z') || (last[0]>='0' && last[0]<='9')))key=last[0];
            else if(last=="Enter")key=0x0D;else if(last=="Esc")key=0x1B;else if(last=="Tab")key=0x09;else if(last=="Insert")key=0x2D;
            else if(last=="/")key=0xBF;else if(last==",")key=0xBC;
            if(key==0)throw new ArgumentException("不支持的快捷键："+combo);
            var events=new List<INPUT>();foreach(ushort modifier in modifiers)events.Add(Key(modifier,false));
            events.Add(Key(key,false));events.Add(Key(key,true));for(int i=modifiers.Count-1;i>=0;i--)events.Add(Key(modifiers[i],true));return events.ToArray();
        }
        internal static async Task SendNavigation(Form owner,string combo,Action check=null)
        {
            INPUT[] events=NavigationChord(combo);await ReleaseModifiers(owner);Cancelled(owner);if(check!=null)check();SendEvents(events);
        }
        internal static bool HasEditableFocus(IntPtr root)
        {
            try {
                IntPtr focus=Focus(root);uint rootPid,focusPid;GetWindowThreadProcessId(root,out rootPid);GetWindowThreadProcessId(focus,out focusPid);
                var cls=new StringBuilder(200);GetClassName(focus,cls,cls.Capacity);string name=cls.ToString();
                bool nativeEdit=name.Equals("Edit",StringComparison.OrdinalIgnoreCase) || name.StartsWith("WindowsForms10.EDIT",StringComparison.OrdinalIgnoreCase) || name.StartsWith("RichEdit",StringComparison.OrdinalIgnoreCase);
                if(nativeEdit && rootPid==focusPid && (GetWindowLongPtr(focus,-16).ToInt64() & (0x20|0x800))==0 && GetWindowTextLength(focus)==0)return true;
                var element=System.Windows.Automation.AutomationElement.FocusedElement;
                if(element==null || element.Current.IsPassword || !element.Current.HasKeyboardFocus || !IsEditableType(element.Current.ControlType))return false;
                uint pid;GetWindowThreadProcessId(root,out pid);if(element.Current.ProcessId!=(int)pid)return false;
                object value;
                return element.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern,out value) && !((System.Windows.Automation.ValuePattern)value).Current.IsReadOnly && string.IsNullOrWhiteSpace(((System.Windows.Automation.ValuePattern)value).Current.Value);
            }catch(System.Windows.Automation.ElementNotAvailableException){return false;}catch(COMException){return false;}
        }

        internal static bool IsEditableType(System.Windows.Automation.ControlType type)
        {return type==System.Windows.Automation.ControlType.Edit || type==System.Windows.Automation.ControlType.ComboBox;}
        internal static bool IsComposerName(string label)
        {
            string name=(label??"").ToLowerInvariant();
            if(new[]{"search","filter","搜索","查找","筛选"}.Any(v=>name.Contains(v)))return false;
            return new[]{"message","prompt","composer","消息","提问","询问","描述任务","任务描述","和 codex 一起工作","work with codex","随心输入"}.Any(v=>name.Contains(v));
        }

        internal static bool HasNamedComposerFocus(IntPtr root)
        {
            if(!HasEditableFocus(root))return false;
            try {
                var element=System.Windows.Automation.AutomationElement.FocusedElement;
                return element!=null && IsComposerName(element.Current.Name);
            }catch(System.Windows.Automation.ElementNotAvailableException){return false;}catch(COMException){return false;}
        }
        internal static async Task PickAndPaste(Form owner, string text, string pasteKey, string sendKey, int delay)
        {
            if (outputBusy) throw new InvalidOperationException("另一个投递正在进行。");
            outputBusy = true;
            try { await PickCore(owner,text,pasteKey,sendKey,delay,IntPtr.Zero,0,null,null,null); }
            finally { outputBusy = false; }
        }
        internal static Task PickAndPasteForClient(Form owner,string text,string pasteKey,string sendKey,int delay,IntPtr root,uint pid,ClipboardLease lease,Action<ClipboardLease> update,Action started)
        {
            return PickCore(owner,text,pasteKey,sendKey,delay,root,pid,lease,update,started);
        }
        private static async Task PickCore(Form owner,string text,string pasteKey,string sendKey,int delay,IntPtr expectedRoot,uint expectedPid,ClipboardLease lease,Action<ClipboardLease> update,Action started)
        {
            {
                using (PickHint hint = new PickHint(sendKey != null))
                {
                    hint.Show();
                    Stopwatch elapsed = Stopwatch.StartNew();
                    bool armed = false, pressed = false;
                    while (true)
                    {
                        Cancelled(owner);
                        if (elapsed.ElapsedMilliseconds >= 20000) throw new InvalidOperationException("选择超时，填写内容已保留。");
                        bool down = Down(1);
                        if (!down && !pressed) armed = true;
                        if (armed && down) pressed = true;
                        if (pressed && !down) break;
                        await Task.Delay(8);
                    }
                    // Resolve the destination on release, after the user's actual click has focused it.
                    POINT point; GetCursorPos(out point);
                    IntPtr root = GetAncestor(WindowFromPoint(point), 2);
                    uint pid = TargetPid(root);
                    if(expectedRoot!=IntPtr.Zero && (root!=expectedRoot || pid!=expectedPid))throw new InvalidOperationException("请选择已指定客户端窗口中的输入框。");
                    await ReleaseModifiers(owner);
                    SetForegroundWindow(root);
                    await Task.Delay(80);
                    Check(root, pid, IntPtr.Zero);
                    POINT stable; GetCursorPos(out stable);
                    if (Math.Abs(stable.X - point.X) > 6 || Math.Abs(stable.Y - point.Y) > 6 || GetAncestor(WindowFromPoint(stable), 2) != root)
                        throw new InvalidOperationException("松开后鼠标或落点窗口已变化，已取消粘贴。");
                    // Do not synthesize a second click: that could select and replace existing text.
                    await Task.Delay(100);
                    hint.Hide();
                    await PasteCore(owner,text,pasteKey,sendKey,delay,root,pid,lease,update,started);
                }
            }
        }

        // Also used by the isolated native regression harness; production calls it only after picking.
        internal static async Task PasteToTarget(Form owner, string text, string pasteKey, string sendKey, int delay, IntPtr root, uint pid)
        { await PasteCore(owner,text,pasteKey,sendKey,delay,root,pid,null,null,null); }
        internal static Task PasteWithLease(Form owner,string text,string pasteKey,string sendKey,int delay,IntPtr root,uint pid,ClipboardLease lease,Action<ClipboardLease> update,Action started)
        { return PasteCore(owner,text,pasteKey,sendKey,delay,root,pid,lease,update,started); }
        private static async Task PasteCore(Form owner,string text,string pasteKey,string sendKey,int delay,IntPtr root,uint pid,ClipboardLease sharedLease,Action<ClipboardLease> update,Action onStarted)
        {
            if (Encoding.UTF8.GetByteCount(text) > 1000000 || text.IndexOf('\0') >= 0)
                throw new InvalidOperationException("提示词超过 1 MB 或含有空字符。");
            Chord(pasteKey); if (sendKey != null) Chord(sendKey);
            await ReleaseModifiers(owner);
            TargetPid(root);
            Check(root, pid, IntPtr.Zero);
            SetForegroundWindow(root);
            await Task.Delay(120);
            Check(root, pid, IntPtr.Zero);
            IntPtr focus = Focus(root);
            CheckSecure(root, focus);
            ClipboardLease lease = sharedLease;
            bool started = false;
            string restoreError = null;
            Exception failure = null;
            try
            {
                if(update==null)lease=await ClipboardLease.Replace(owner.Handle,text);
                else { if(lease==null)lease=await ClipboardLease.Capture(owner.Handle);update(lease);await lease.WriteNext(text); }
                await Task.Delay(150);
                await lease.VerifyReplacement();
                Cancelled(owner); Check(root, pid, focus);
                started = true;
                if(onStarted!=null)onStarted();
                SendChord(pasteKey);
                // Chromium reads clipboard data asynchronously after receiving the
                // shortcut; restoring immediately can replace it before that read.
                await Task.Delay(500);
                if(update==null) { restoreError = await lease.Restore(); lease = null; }
                if (sendKey != null)
                {
                    await Task.Delay(Math.Max(100, Math.Min(3000, delay)));
                    Cancelled(owner); await ReleaseModifiers(owner);
                    Check(root, pid, focus); SendChord(sendKey);
                }
            }
            catch (Exception e) { failure = e; }
            if (lease != null && update==null) restoreError = await lease.Restore();
            if (failure != null || restoreError != null)
                throw new DeliveryException((started ? "粘贴按键可能已执行，请先检查输入框，勿重复投递。\r\n" : "未执行粘贴，填写内容已保留。\r\n") + (failure == null ? "" : failure.Message) + (restoreError == null ? "" : "\r\n" + restoreError), started);
        }
    }

    internal sealed class ClipboardLease
    {
        [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
        [DllImport("user32.dll", SetLastError = true)] private static extern uint EnumClipboardFormats(uint format);
        [DllImport("user32.dll")] private static extern bool IsClipboardFormatAvailable(uint format);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClipboardFormatName(uint format, StringBuilder name, int size);
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint format, IntPtr data);
        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr size);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr data);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr data);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr data);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr data);
        [DllImport("kernel32.dll", EntryPoint = "SetLastError")] private static extern void ClearError(uint value);
        private readonly List<KeyValuePair<uint, byte[]>> backup = new List<KeyValuePair<uint, byte[]>>();
        private readonly IntPtr owner;
        private uint sequence;
        private bool eligible = true;
        private string replacementText;
        private ClipboardLease(IntPtr owner) { this.owner = owner; }

        private static async Task Open(IntPtr owner)
        {
            for (int i = 0; i < 20; i++) { if (OpenClipboard(owner)) return; await Task.Delay(10); }
            throw new IOException("剪贴板正被其他程序占用，请稍后重试。");
        }
        internal static async Task<ClipboardLease> Capture(IntPtr owner)
        {
            ClipboardLease lease = new ClipboardLease(owner);
            await Open(owner);
            try { lease.Snapshot(); lease.sequence = GetClipboardSequenceNumber(); }
            finally { CloseClipboard(); }
            return lease;
        }
        private void Snapshot()
        {
            long total = 0;
            uint format = 0;
            while (true)
            {
                ClearError(0);
                format = EnumClipboardFormats(format);
                if (format == 0)
                {
                    if (Marshal.GetLastWin32Error() != 0) throw new IOException("无法完整枚举剪贴板，已保留原内容。");
                    break;
                }
                if (format >= 0xC000)
                {
                    StringBuilder name = new StringBuilder(256); GetClipboardFormatName(format, name, name.Capacity);
                    if (name.ToString() == "DataObject" || name.ToString() == "Ole Private Data") continue;
                }
                if (format == 2 || format == 9)
                {
                    if (IsClipboardFormatAvailable(8) || IsClipboardFormatAvailable(17)) continue;
                    throw new IOException("剪贴板图片没有可恢复的 DIB 数据，已保留原内容。");
                }
                if (format == 3 || format == 14 || (format >= 0x80 && format <= 0x8F))
                    throw new IOException("剪贴板含有无法完整恢复的特殊格式，已保留原内容。可使用复制或拖入。");
                IntPtr data = GetClipboardData(format);
                ulong length = GlobalSize(data).ToUInt64();
                if (data == IntPtr.Zero || length == 0 || length > 16 * 1024 * 1024 || total + (long)length > 64 * 1024 * 1024)
                    throw new IOException("剪贴板格式无法完整备份或超过大小上限，已保留原内容。");
                IntPtr ptr = GlobalLock(data);
                if (ptr == IntPtr.Zero) throw new IOException("剪贴板格式无法读取，已保留原内容。");
                byte[] bytes = new byte[(int)length];
                try { Marshal.Copy(ptr, bytes, 0, bytes.Length); }
                finally { GlobalUnlock(data); }
                backup.Add(new KeyValuePair<uint, byte[]>(format, bytes)); total += bytes.Length;
            }
        }
        private static IntPtr Allocate(byte[] bytes)
        {
            IntPtr data = GlobalAlloc(2, new UIntPtr((uint)Math.Max(1, bytes.Length)));
            if (data == IntPtr.Zero) throw new OutOfMemoryException("无法分配剪贴板内存。");
            IntPtr ptr = GlobalLock(data);
            if (ptr == IntPtr.Zero) { GlobalFree(data); throw new IOException("无法写入剪贴板内存。"); }
            try { Marshal.Copy(bytes, 0, ptr, bytes.Length); }
            finally { GlobalUnlock(data); }
            return data;
        }
        internal static async Task<ClipboardLease> Replace(IntPtr owner, string text)
        {
            ClipboardLease lease = new ClipboardLease(owner) { replacementText = text };
            IntPtr data = Allocate(Encoding.Unicode.GetBytes(text + "\0"));
            bool opened = false, emptied = false;
            Exception failure = null;
            try
            {
                await Open(owner); opened = true;
                lease.Snapshot();
                if (!EmptyClipboard()) throw new IOException("无法写入剪贴板。");
                emptied = true;
                if (SetClipboardData(13, data) == IntPtr.Zero) throw new IOException("无法设置待粘贴文本。");
                data = IntPtr.Zero;
            }
            catch (Exception e)
            {
                failure = e;
            }
            finally
            {
                if (opened) CloseClipboard();
                if (data != IntPtr.Zero) GlobalFree(data);
            }
            // CloseClipboard publishes the new data and may advance the sequence.
            lease.sequence = GetClipboardSequenceNumber();
            lease.eligible = GetClipboardOwner() == owner;
            if (failure != null)
            {
                if (emptied) await lease.Restore();
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
            return lease;
        }
        internal async Task WriteNext(string text)
        {
            IntPtr data=Allocate(Encoding.Unicode.GetBytes(text+"\0"));bool opened=false,emptied=false;Exception failure=null;
            try {
                await Open(owner);opened=true;
                if(replacementText==null ? GetClipboardSequenceNumber()!=sequence : (!OwnsReplacement(sequence,true) || !StillContainsReplacement()))throw new IOException("投递期间剪贴板已被更新，已保留新内容并停止操作。");
                if(!EmptyClipboard())throw new IOException("无法写入剪贴板。");
                emptied=true;
                if(SetClipboardData(13,data)==IntPtr.Zero)throw new IOException("无法设置待粘贴文本。");
                data=IntPtr.Zero;replacementText=text;
            } catch(Exception e){failure=e;} finally {
                if(opened)CloseClipboard();if(data!=IntPtr.Zero)GlobalFree(data);
                if(emptied){sequence=GetClipboardSequenceNumber();eligible=GetClipboardOwner()==owner;}
            }
            if(failure!=null) {
                if(emptied)await Restore(sequence,false);
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
        }
        internal async Task VerifyReplacement()
        {
            await Open(owner);
            try { if(!OwnsReplacement(sequence,true) || !StillContainsReplacement())throw new IOException("待粘贴的剪贴板内容已变化，已停止输出。"); }
            finally {CloseClipboard();}
        }
        internal Task<string> Restore() { return Restore(sequence, true); }
        internal Task<string> Restore(uint expectedSequence) { return Restore(expectedSequence, false); }
        private bool OwnsReplacement(uint expectedSequence, bool allowOwned)
        {
            return eligible && (GetClipboardSequenceNumber() == expectedSequence || (allowOwned && GetClipboardOwner() == owner));
        }
        private bool StillContainsReplacement()
        {
            if (replacementText == null) return false;
            IntPtr data = GetClipboardData(13);
            if (data == IntPtr.Zero || GlobalSize(data).ToUInt64() < ((ulong)replacementText.Length + 1) * 2) return false;
            IntPtr ptr = GlobalLock(data);
            if (ptr == IntPtr.Zero) return false;
            try
            {
                for (int i = 0; i < replacementText.Length; i++)
                    if (unchecked((ushort)Marshal.ReadInt16(ptr, i * 2)) != replacementText[i]) return false;
                return Marshal.ReadInt16(ptr, replacementText.Length * 2) == 0;
            }
            finally { GlobalUnlock(data); }
        }
        private async Task<string> Restore(uint expectedSequence, bool allowOwned)
        {
            // Chromium can request synthesized clipboard formats and advance its
            // sequence without changing the owner. Match PromptDock's owner-or-sequence
            // check; an external copy changes both and must be left untouched.
            if (!OwnsReplacement(expectedSequence, allowOwned)) return null;
            List<KeyValuePair<uint, IntPtr>> prepared = new List<KeyValuePair<uint, IntPtr>>();
            bool opened = false;
            try
            {
                foreach (var item in backup) prepared.Add(new KeyValuePair<uint, IntPtr>(item.Key, Allocate(item.Value)));
                await Open(owner); opened = true;
                if (!OwnsReplacement(expectedSequence, allowOwned)) return null;
                // Some OLE copies can retain this process's clipboard owner.
                // Confirm that the payload is still ours before restoring it.
                if (allowOwned && !StillContainsReplacement()) return null;
                if (!EmptyClipboard()) throw new IOException("无法恢复剪贴板。");
                for (int i = 0; i < prepared.Count; i++)
                {
                    var item = prepared[i];
                    if (SetClipboardData(item.Key, item.Value) == IntPtr.Zero) throw new IOException("部分剪贴板格式未能恢复。");
                    prepared[i] = new KeyValuePair<uint, IntPtr>(item.Key, IntPtr.Zero);
                }
                return null;
            }
            catch (Exception e) { return "剪贴板恢复未完成：" + e.Message; }
            finally
            {
                if (opened) CloseClipboard();
                foreach (var item in prepared) if (item.Value != IntPtr.Zero) GlobalFree(item.Value);
            }
        }
    }
}
