using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace ICTCKey
{
    // Bộ gõ tích hợp: hook bàn phím mức thấp, biến đổi qua VietEngine rồi gửi lại bằng SendInput.
    internal sealed class InputHook : IDisposable
    {
        private const int WhKeyboardLl = 13, WhMouseLl = 14;
        private const int WmKeyDown = 0x100, WmKeyUp = 0x101, WmSysKeyDown = 0x104, WmSysKeyUp = 0x105;
        private const uint InjectedFlag = 0x10;
        private static readonly IntPtr Tag = new IntPtr(0x49435443);

        private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KbdHook { public uint Vk, Scan, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput { public int Dx, Dy; public uint Data, Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        private struct KeyInput { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyInput Key;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Input { public uint Type; public InputUnion U; }
        [StructLayout(LayoutKind.Sequential)]
        private struct GuiThreadInfo
        {
            public uint Size, Flags;
            public IntPtr Active, Focus, Capture, MenuOwner, MoveSize, Caret;
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int ToUnicodeEx(uint vk, uint scan, byte[] state, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder buffer,
            int size, uint flags, IntPtr layout);
        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint thread);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]
        private static extern short GetKeyState(int vk);
        [DllImport("user32.dll")]
        private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder name, int count);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowStyle(IntPtr window, int index);

        private readonly InputSettings settings;
        private readonly VietEngine engine = new VietEngine();
        private readonly HookProc keyProc, mouseProc;
        private readonly byte[] translateState = new byte[256];
        private readonly StringBuilder translateBuffer = new StringBuilder(8);
        private IntPtr keyHook = IntPtr.Zero, mouseHook = IntPtr.Zero;
        private SynchronizationContext dispatcher;
        private bool vietnamese;
        private bool ctrl, shift, alt, win, armed;
        private bool bypass, capsNext, sentenceEnd;
        private IntPtr lastWindow, lastFocus;
        private uint shortcutDown;
        private string currentApp = "";
        private bool currentExcluded, focusIsEdit;
        private uint foregroundThread;
        private readonly StringBuilder english = new StringBuilder();

        public event EventHandler ModeChanged;
        public event EventHandler UserModeChanged;
        public event EventHandler ConvertRequested;

        public InputHook(InputSettings settings)
        {
            this.settings = settings;
            vietnamese = settings.Vietnamese;
            keyProc = KeyProc;
            mouseProc = MouseProc;
            Reload();
        }

        public bool Running { get { return keyHook != IntPtr.Zero; } }
        public bool Vietnamese { get { return vietnamese; } }
        public string CurrentApp { get { return currentApp; } }

        public void Reload()
        {
            engine.Method = (InputMethod)settings.Method;
            engine.ModernTone = settings.ModernTone;
            engine.AllowFreeLetters = settings.FreeLetters;
            engine.FreeTone = settings.FreeTone;
            engine.Decomposed = settings.Decomposed;
            engine.QuickTelex = settings.QuickTelex;
            english.Length = 0;
            engine.Reset();
            bypass = false;
            currentExcluded = settings.IsExcluded(currentApp);
        }

        public void Start()
        {
            if (Running) return;
            dispatcher = SynchronizationContext.Current;
            IntPtr module = GetModuleHandle(null);
            keyHook = SetWindowsHookEx(WhKeyboardLl, keyProc, module, 0);
            if (keyHook == IntPtr.Zero) throw new InvalidOperationException("Không cài được hook bàn phím. Hãy thử mở lại ICTC Key.");
            mouseHook = SetWindowsHookEx(WhMouseLl, mouseProc, module, 0);
            if (mouseHook == IntPtr.Zero)
            {
                UnhookWindowsHookEx(keyHook);
                keyHook = IntPtr.Zero;
                throw new InvalidOperationException("Không theo dõi được thao tác đổi vị trí nhập. Hãy mở lại ICTC Key.");
            }
            engine.Reset();
            RaiseMode();
        }

        public void Stop()
        {
            if (keyHook != IntPtr.Zero) UnhookWindowsHookEx(keyHook);
            if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
            keyHook = mouseHook = IntPtr.Zero;
            engine.Reset();
            lastWindow = lastFocus = IntPtr.Zero;
            armed = bypass = capsNext = sentenceEnd = false;
            shortcutDown = 0;
            RaiseMode();
        }

        public void SetVietnamese(bool value)
        {
            SetVietnamese(value, false);
        }

        private void SetVietnamese(bool value, bool fromHook)
        {
            if (vietnamese == value) return;
            vietnamese = value;
            settings.Vietnamese = value;
            engine.Reset();
            bypass = false;
            capsNext = false;
            if (settings.SmartSwitch && currentApp.Length > 0) settings.AppModes[currentApp] = value;
            if (settings.Beep) System.Media.SystemSounds.Asterisk.Play();
            NotifyMode(true, fromHook);
        }

        public void Toggle() { SetVietnamese(!vietnamese); }

        private void RaiseMode()
        {
            var handler = ModeChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private void NotifyMode(bool user, bool defer)
        {
            SendOrPostCallback notify = _ =>
            {
                RaiseMode();
                var handler = UserModeChanged;
                if (user && handler != null) handler(this, EventArgs.Empty);
            };
            if (defer && dispatcher != null) dispatcher.Post(notify, null);
            else notify(null);
        }

        public void Dispose() { Stop(); }

        private IntPtr MouseProc(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                int message = wParam.ToInt32();
                if (message == 0x201 || message == 0x204 || message == 0x207 || message == 0x20B)
                    ResetAtCaret();
            }
            return CallNextHookEx(mouseHook, code, wParam, lParam);
        }

        private IntPtr KeyProc(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0)
            {
                try
                {
                    var key = (KbdHook)Marshal.PtrToStructure(lParam, typeof(KbdHook));
                    if (key.Extra != Tag)
                    {
                        if ((key.Flags & InjectedFlag) != 0) ResetAtCaret();
                        else if (Handle(wParam.ToInt32(), key)) return new IntPtr(1);
                    }
                }
                catch (Exception) { engine.Reset(); }
            }
            return CallNextHookEx(keyHook, code, wParam, lParam);
        }

        private int Mods() { return (ctrl ? 1 : 0) | (shift ? 2 : 0) | (alt ? 4 : 0) | (win ? 8 : 0); }

        private bool IsUsLayout()
        {
            return (GetKeyboardLayout(foregroundThread).ToInt64() & 0xFFFF) == 0x0409;
        }

        // Khi tắt tiếng Việt: chỉ theo dõi chữ cái/chữ số để mở rộng gõ tắt bằng Space.
        private bool EnglishMacro(KbdHook key)
        {
            if (ctrl || alt || win) { english.Length = 0; return false; }
            switch (key.Vk)
            {
                case 0x08: if (english.Length > 0) english.Length--; return false;
                case 0x20: return ExpandEnglish(key);
                case 0x0D: case 0x09: case 0x1B: case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26:
                case 0x27: case 0x28: case 0x2D: case 0x2E: english.Length = 0; return false;
            }
            if (key.Vk >= 0x70 && key.Vk <= 0x87) { english.Length = 0; return false; }
            char typed = Translate(key);
            if (IsAsciiLetter(typed) || (typed >= '0' && typed <= '9'))
            {
                if (english.Length >= 64) english.Length = 0;
                english.Append(typed);
            }
            else english.Length = 0;
            return false;
        }

        private bool ExpandEnglish(KbdHook key)
        {
            string word = english.ToString(), body;
            english.Length = 0;
            if (word.Length == 0 || !settings.Macros.TryGetValue(word, out body)) return false;
            var inputs = new List<Input>();
            AddBackspaces(inputs, word.Length);
            AddText(inputs, body);
            AddVirtualKey(inputs, 0x20, key.Scan);
            return Send(inputs);
        }

        private static bool IsCtrl(uint vk) { return vk == 0xA2 || vk == 0xA3 || vk == 0x11; }
        private static bool IsShift(uint vk) { return vk == 0xA0 || vk == 0xA1 || vk == 0x10; }
        private static bool IsAlt(uint vk) { return vk == 0xA4 || vk == 0xA5 || vk == 0x12; }
        private static bool IsWin(uint vk) { return vk == 0x5B || vk == 0x5C; }

        private bool Handle(int message, KbdHook key)
        {
            bool down = message == WmKeyDown || message == WmSysKeyDown;
            uint vk = key.Vk;
            if (shortcutDown != 0 && vk == shortcutDown)
            {
                if (!down) shortcutDown = 0;
                return true;
            }

            if (IsCtrl(vk) || IsShift(vk) || IsAlt(vk) || IsWin(vk))
            {
                if (IsCtrl(vk)) ctrl = down;
                else if (IsShift(vk)) shift = down;
                else if (IsAlt(vk)) alt = down;
                else win = down;
                if (down) armed = settings.SwitchKey == 0 && settings.SwitchMods != 0 && Mods() == settings.SwitchMods;
                else if (armed)
                {
                    armed = false;
                    TrackForeground();
                    SetVietnamese(!vietnamese, true);
                }
                return false;
            }
            if (!down) return false;
            armed = false;
            // Đồng bộ lại phím bổ trợ phòng khi bỏ lỡ sự kiện nhả phím.
            ctrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
            alt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
            win = (GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0;
            shift = (GetAsyncKeyState(0x10) & 0x8000) != 0;

            TrackForeground();
            int mods = Mods();
            if (settings.SwitchKey != 0 && vk == (uint)settings.SwitchKey && mods == settings.SwitchMods)
            {
                shortcutDown = vk;
                SetVietnamese(!vietnamese, true);
                return true;
            }
            if (settings.ConvertEnabled && settings.ConvertKey != 0 && vk == (uint)settings.ConvertKey && mods == settings.ConvertMods)
            {
                shortcutDown = vk;
                var handler = ConvertRequested;
                if (handler != null)
                {
                    if (dispatcher != null) dispatcher.Post(_ => handler(this, EventArgs.Empty), null);
                    else handler(this, EventArgs.Empty);
                }
                return true;
            }
            if (currentExcluded || foregroundThread == 0 ||
                (focusIsEdit && (GetWindowStyle(lastFocus, -16) & 0x20) != 0))
            {
                ResetAtCaret();
                return false;
            }
            if (!vietnamese) return settings.MacroEnabled && settings.MacroInEnglish && EnglishMacro(key);
            if (settings.OffNonUs && !IsUsLayout()) { ResetAtCaret(); return false; }
            if (ctrl || alt || win) { ResetAtCaret(); return false; }

            switch (vk)
            {
                case 0x08: return Backspace();
                case 0x20: return Boundary(key, 0x20, " ");
                case 0x0D: return Boundary(key, 0x0D, "\r");
                case 0x09: return Boundary(key, 0x09, "\t");
                case 0x1B: case 0x21: case 0x22: case 0x23: case 0x24: case 0x25: case 0x26:
                case 0x27: case 0x28: case 0x2D: case 0x2E:
                    ResetAtCaret(); return false;
            }
            if (vk >= 0x70 && vk <= 0x87) { ResetAtCaret(); return false; }

            char typed = Translate(key);
            if (typed == '\0') { ResetAtCaret(); return false; }
            if (IsAsciiLetter(typed) || (engine.Method == InputMethod.Vni && typed >= '0' && typed <= '9' && !engine.Empty))
                return Letter(typed);
            if (Char.IsLetter(typed) || typed >= '0' && typed <= '9')
            {
                bypass = true;
                engine.Reset();
                capsNext = false;
                sentenceEnd = false;
                return false;
            }
            return Boundary(key, 0, typed.ToString());
        }

        private static bool IsAsciiLetter(char c) { return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z'); }

        private char Translate(KbdHook key)
        {
            translateState[0x10] = shift ? (byte)0x80 : (byte)0;
            translateState[0x14] = (byte)(GetKeyState(0x14) & 1);
            translateState[0x90] = (byte)(GetKeyState(0x90) & 1);
            IntPtr layout = GetKeyboardLayout(foregroundThread);
            translateBuffer.Clear();
            int count = ToUnicodeEx(key.Vk, key.Scan, translateState, translateBuffer, translateBuffer.Capacity, 4, layout);
            return count == 1 && translateBuffer.Length == 1 ? translateBuffer[0] : '\0';
        }

        private void TrackForeground()
        {
            IntPtr window = GetForegroundWindow();
            uint pid = 0;
            foregroundThread = window == IntPtr.Zero ? 0 : GetWindowThreadProcessId(window, out pid);
            var info = new GuiThreadInfo { Size = (uint)Marshal.SizeOf(typeof(GuiThreadInfo)) };
            IntPtr focus = foregroundThread != 0 && GetGUIThreadInfo(foregroundThread, ref info) ? info.Focus : IntPtr.Zero;
            if (focus != lastFocus)
            {
                lastFocus = focus;
                ResetAtCaret();
                var nameBuffer = new StringBuilder(128);
                focusIsEdit = focus != IntPtr.Zero && GetClassName(focus, nameBuffer, nameBuffer.Capacity) > 0 &&
                    nameBuffer.ToString().IndexOf("edit", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            if (window == lastWindow) return;
            lastWindow = window;
            ResetAtCaret();
            string name = "";
            try
            {
                if (pid != 0)
                    using (var process = Process.GetProcessById((int)pid)) name = process.ProcessName;
            }
            catch (Exception) { }
            currentApp = name;
            currentExcluded = settings.IsExcluded(name);
            bool saved;
            if (settings.SmartSwitch && name.Length > 0 && settings.AppModes.TryGetValue(name, out saved) && saved != vietnamese)
            {
                vietnamese = saved;
                settings.Vietnamese = saved;
                NotifyMode(false, true);
            }
        }

        private bool Letter(char typed)
        {
            if (bypass) return false;
            if (engine.Length >= 64)
            {
                ResetAtCaret();
                bypass = true;
                return false;
            }
            char use = typed;
            if (settings.AutoCaps && capsNext && engine.Empty && Char.IsLower(typed)) use = Char.ToUpperInvariant(typed);
            capsNext = false;
            sentenceEnd = false;
            string before = engine.Shown;
            engine.Feed(use);
            string after = engine.Shown;
            if (after == before + typed) return false;
            return SendDiff(before, after);
        }

        private bool Backspace()
        {
            if (engine.Empty || bypass) { if (bypass) { bypass = false; } return false; }
            string before = engine.Shown;
            engine.Backspace();
            return SendDiff(before, engine.Shown);
        }

        // Mở rộng mã gõ tắt bằng Space; các dấu phân cách khác chỉ kết thúc âm tiết.
        private bool Boundary(KbdHook key, uint vk, string text)
        {
            string replacement = null, shown = engine.Shown;
            if (!engine.Empty && !bypass)
            {
                string body;
                if (vk == 0x20 && settings.MacroEnabled && (settings.Macros.TryGetValue(engine.Raw, out body) ||
                    settings.Macros.TryGetValue(shown, out body))) replacement = body;
                else if (settings.SpellRestore && shown != engine.Raw && !engine.IsValidSyllable()) replacement = engine.Raw;
            }
            engine.Reset();
            bypass = false;
            UpdateSentence(vk, text);
            if (replacement == null) return false;
            var inputs = new List<Input>();
            AddBackspaces(inputs, Elements(shown).Count);
            AddText(inputs, replacement);
            if (vk != 0) AddVirtualKey(inputs, (ushort)vk, key.Scan); else AddText(inputs, text);
            return Send(inputs);
        }

        private void ResetAtCaret()
        {
            engine.Reset();
            english.Length = 0;
            bypass = capsNext = sentenceEnd = false;
        }

        private void UpdateSentence(uint vk, string text)
        {
            if (vk == 0x0D) { capsNext = true; sentenceEnd = false; return; }
            if (vk == 0x20 || vk == 0x09)
            {
                if (sentenceEnd) capsNext = true;
                return;
            }
            sentenceEnd = text == "." || text == "?" || text == "!";
            if (!sentenceEnd) capsNext = false;
        }

        private static List<string> Elements(string text)
        {
            var list = new List<string>();
            var enumerator = StringInfo.GetTextElementEnumerator(text);
            while (enumerator.MoveNext()) list.Add((string)enumerator.Current);
            return list;
        }

        private bool SendDiff(string before, string after)
        {
            var a = Elements(before);
            var b = Elements(after);
            int common = 0;
            while (common < a.Count && common < b.Count && a[common] == b[common]) common++;
            var inputs = new List<Input>();
            AddBackspaces(inputs, a.Count - common);
            AddText(inputs, String.Concat(b.Skip(common)));
            return Send(inputs);
        }

        private static Input Key(ushort vk, ushort scan, uint flags)
        {
            return new Input { Type = 1, U = new InputUnion { Key = new KeyInput { Vk = vk, Scan = scan, Flags = flags, Extra = Tag } } };
        }

        private static void AddBackspaces(List<Input> list, int count)
        {
            for (int i = 0; i < count; i++)
            {
                list.Add(Key(0x08, 0, 0));
                list.Add(Key(0x08, 0, 2));
            }
        }

        private static void AddVirtualKey(List<Input> list, ushort vk, uint scan)
        {
            list.Add(Key(vk, (ushort)scan, 0));
            list.Add(Key(vk, (ushort)scan, 2));
        }

        private static void AddText(List<Input> list, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r') { AddVirtualKey(list, 0x0D, 0); if (i + 1 < text.Length && text[i + 1] == '\n') i++; continue; }
                if (c == '\n') { AddVirtualKey(list, 0x0D, 0); continue; }
                if (c == '\t') { AddVirtualKey(list, 0x09, 0); continue; }
                list.Add(Key(0, c, 4));
                list.Add(Key(0, c, 6));
            }
        }

        private bool Send(List<Input> inputs)
        {
            if (inputs.Count == 0) return true;
            uint sent = SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Input)));
            if (sent == inputs.Count) return true;
            ResetAtCaret();
            bypass = true;
            return sent != 0;
        }
    }
}
