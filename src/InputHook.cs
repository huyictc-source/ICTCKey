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
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref uint size);

        private static readonly HashSet<string> AutoCompleteApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "brave", "opera", "vivaldi", "firefox", "coccoc",
            "zalo", "code", "notion", "excel", "slack", "discord", "ms-teams", "teams", "electron"
        };

        private readonly InputSettings settings;
        private readonly VietEngine engine = new VietEngine();
        private readonly MacroTrie macroTrie = new MacroTrie();
        private readonly Dictionary<IntPtr, string> windowAppCache = new Dictionary<IntPtr, string>(32);
        private readonly HookProc keyProc, mouseProc;
        private readonly byte[] translateState = new byte[256];
        private readonly StringBuilder translateBuffer = new StringBuilder(8);
        private readonly StringBuilder pathBuffer = new StringBuilder(260);
        private IntPtr keyHook = IntPtr.Zero, mouseHook = IntPtr.Zero;
        private SynchronizationContext dispatcher;
        private bool vietnamese;
        private bool ctrl, shift, alt, win, armed;
        private bool bypass, capsNext, sentenceEnd;
        private IntPtr lastWindow, lastFocus;
        private uint shortcutDown;
        private string currentApp = "";
        private bool currentExcluded, focusIsEdit, currentAutoCompleteApp;
        private uint foregroundThread;
        private readonly StringBuilder english = new StringBuilder();
        private string lastWord = "";
        private bool justSpaced;
        private int lastSpaceTick;
        private string undoShown, undoOriginal, undoKey;
        private readonly Dictionary<string, int> undoCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int FixedCount { get; private set; }
        public int LearnedIgnoredCount { get; private set; }
        public string LastFix { get; private set; }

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
            macroTrie.Rebuild(settings.Macros);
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
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
            engine.Reset();
            Diagnostics.Log(settings.DiagnosticLog, "HOOK", "Start OK (Method=" + settings.Method + ", FreeTone=" + settings.FreeTone + ")");
            RaiseMode();
        }

        public void Stop()
        {
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            if (keyHook != IntPtr.Zero) UnhookWindowsHookEx(keyHook);
            if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
            keyHook = mouseHook = IntPtr.Zero;
            engine.Reset();
            lastWindow = lastFocus = IntPtr.Zero;
            windowAppCache.Clear();
            armed = bypass = capsNext = sentenceEnd = false;
            shortcutDown = 0;
            Diagnostics.Log(settings.DiagnosticLog, "HOOK", "Stop");
            RaiseMode();
        }

        // Tự động cài lại hook sau khi Windows tỉnh dậy từ chế độ Sleep/Hibernate để tránh mất hook ngầm.
        private void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode != Microsoft.Win32.PowerModes.Resume || !Running) return;
            Diagnostics.Log(settings.DiagnosticLog, "POWER", "Resume -> Rehook");
            SendOrPostCallback rehook = _ =>
            {
                try { Stop(); Start(); }
                catch (Exception) { }
            };
            if (dispatcher != null) dispatcher.Post(rehook, null);
            else rehook(null);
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
            if (word.Length == 0 || !macroTrie.TryGet(word, out body)) return false;
            if (settings.MacroUseClipboard) return SendViaClipboard(word.Length, body, 0x20, key.Scan, null);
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
            if (IsAsciiLetter(typed) ||
                (engine.Method == InputMethod.Vni && typed >= '0' && typed <= '9' && !engine.Empty) ||
                (engine.Method == InputMethod.Viqr && !engine.Empty && "'`?~.^+( \\".IndexOf(typed) >= 0 && typed != ' '))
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

        // Tra cứu tên tiến trình bằng Win32 OpenProcess + QueryFullProcessImageName (< 0.05ms, tránh timeout hook).
        private string QueryProcessName(uint pid)
        {
            if (pid == 0) return "";
            IntPtr handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle == IntPtr.Zero) return "";
            try
            {
                pathBuffer.Length = 0;
                uint size = (uint)pathBuffer.Capacity;
                if (!QueryFullProcessImageName(handle, 0, pathBuffer, ref size) || size == 0) return "";
                string full = pathBuffer.ToString();
                int slash = full.LastIndexOf('\\');
                string file = slash >= 0 ? full.Substring(slash + 1) : full;
                int dot = file.LastIndexOf('.');
                return dot > 0 ? file.Substring(0, dot) : file;
            }
            catch (Exception) { return ""; }
            finally { CloseHandle(handle); }
        }

        private void TrackForeground()
        {
            IntPtr window = GetForegroundWindow();
            uint pid = 0;
            foregroundThread = window == IntPtr.Zero ? 0 : GetWindowThreadProcessId(window, out pid);
            if (window == lastWindow && !engine.Empty) return;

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

            string name;
            if (!windowAppCache.TryGetValue(window, out name))
            {
                name = QueryProcessName(pid);
                if (windowAppCache.Count >= 64) windowAppCache.Clear();
                if (window != IntPtr.Zero) windowAppCache[window] = name;
            }
            currentApp = name;
            currentExcluded = settings.IsExcluded(name);
            currentAutoCompleteApp = name.Length > 0 && AutoCompleteApps.Contains(name);
            Diagnostics.Log(settings.DiagnosticLog, "APP", "Focus=" + name + " Excluded=" + currentExcluded);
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
            undoShown = undoOriginal = null;
            justSpaced = false;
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
            justSpaced = false;
            // Hoàn tác 1 chạm bằng Backspace ngay sau khi vừa tự sửa chính tả + Tự học nếu hoàn tác >= 2 lần.
            if (settings.AutoCorrectUndo && undoShown != null && undoOriginal != null)
            {
                string from = undoShown, to = undoOriginal, key = undoKey;
                undoShown = undoOriginal = undoKey = null;
                lastWord = "";
                if (!String.IsNullOrEmpty(key)) RecordUndoLearning(key);
                return SendDiff(from, to);
            }
            undoShown = undoOriginal = undoKey = null;
            if (engine.Empty || bypass)
            {
                lastWord = "";
                if (bypass) { bypass = false; }
                return false;
            }
            string before = engine.Shown;
            engine.Backspace();
            return SendDiff(before, engine.Shown);
        }

        // Tự học: nếu người dùng hoàn tác cùng 1 từ/cụm >= 2 lần thì tự thêm vào IgnoredWords để không sửa lại nữa.
        private void RecordUndoLearning(string key)
        {
            int count;
            undoCounts.TryGetValue(key, out count);
            count++;
            undoCounts[key] = count;
            Diagnostics.Log(settings.DiagnosticLog, "UNDO", "Count=" + count);
            if (count < 2) return;
            undoCounts.Remove(key);
            LearnedIgnoredCount++;
            SendOrPostCallback persist = _ =>
            {
                try
                {
                    var list = (settings.IgnoredWords ?? "").Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                    if (!list.Contains(key, StringComparer.OrdinalIgnoreCase))
                    {
                        list.Add(key);
                        settings.IgnoredWords = String.Join(", ", list);
                        settings.Save();
                        Diagnostics.Log(settings.DiagnosticLog, "LEARN", "Added ignored entry");
                    }
                }
                catch (Exception) { }
            };
            if (dispatcher != null) dispatcher.Post(persist, null);
            else persist(null);
        }

        // Mở rộng mã gõ tắt bằng Space; tự sửa chính tả theo ngữ cảnh 1-2 từ; khôi phục từ sai; 2×Space thành ". ".
        private bool Boundary(KbdHook key, uint vk, string text)
        {
            undoShown = undoOriginal = undoKey = null;

            // 2 lần Space nhanh sau một từ → biến thành ". " và bật viết hoa đầu câu tiếp theo.
            if (engine.Empty && !bypass && justSpaced && settings.DoubleSpacePeriod && vk == 0x20 &&
                unchecked(Environment.TickCount - lastSpaceTick) <= 450)
            {
                justSpaced = false;
                lastWord = "";
                capsNext = true;
                sentenceEnd = false;
                undoShown = ". ";
                undoOriginal = "  ";
                undoKey = null;
                var inputs2 = new List<Input>();
                AddBackspaces(inputs2, 1);
                AddText(inputs2, ". ");
                return Send(inputs2);
            }

            // Xóa khoảng trắng thừa ngay trước dấu câu (, . ; : ! ?) khi gõ liên tục.
            if (engine.Empty && !bypass && justSpaced && settings.AutoCorrect && settings.AutoCorrectPunct &&
                vk == 0 && text.Length == 1 && ",.;:!?".IndexOf(text[0]) >= 0)
            {
                justSpaced = false;
                lastWord = "";
                UpdateSentence(vk, text);
                var punctInputs = new List<Input>();
                AddBackspaces(punctInputs, 1);
                AddText(punctInputs, text);
                FixedCount++;
                LastFix = "Bỏ khoảng trắng trước “" + text + "”";
                return Send(punctInputs);
            }

            string replacement = null, shown = engine.Shown;
            string originalSpan = shown;
            bool isMacro = false, isAutoFix = false;
            string wordForHistory = "";

            if (!engine.Empty && !bypass)
            {
                string body;
                if (vk == 0x20 && settings.MacroEnabled && (macroTrie.TryGet(engine.Raw, out body) ||
                    macroTrie.TryGet(shown, out body)))
                {
                    replacement = body;
                    isMacro = true;
                }
                else if (settings.SpellCheck && settings.SpellRestore && engine.ShouldRestoreRaw())
                {
                    replacement = engine.Raw;
                }
                else
                {
                    var fix = LiveCorrector.Check(lastWord, shown, settings);
                    if (fix != null)
                    {
                        originalSpan = fix.Original;
                        replacement = fix.Replacement;
                        isAutoFix = true;
                        FixedCount++;
                        LastFix = fix.Original + " → " + fix.Replacement;
                        int space = replacement.LastIndexOf(' ');
                        wordForHistory = space >= 0 ? replacement.Substring(space + 1) : replacement;
                    }
                    else wordForHistory = shown;
                }
            }
            engine.Reset();
            bypass = false;
            UpdateSentence(vk, text);

            // Lưu từ vừa gõ để kiểm tra ngữ cảnh cụm 2 từ ở từ tiếp theo (chỉ khi ngăn cách bằng 1 dấu cách).
            if (vk == 0x20 && wordForHistory.Length > 0)
            {
                lastWord = wordForHistory;
                justSpaced = true;
                lastSpaceTick = Environment.TickCount;
            }
            else
            {
                lastWord = "";
                justSpaced = false;
            }

            if (replacement == null) return false;

            if (isAutoFix)
            {
                if (vk == 0x20 || vk == 0)
                {
                    string delim = vk == 0x20 ? " " : text;
                    undoShown = replacement + delim;
                    undoOriginal = originalSpan + delim;
                    undoKey = originalSpan;
                }
                return SendMinimalReplacement(originalSpan, replacement, vk, key.Scan, text);
            }

            int backspaces = Elements(shown).Count;
            if (isMacro && settings.MacroUseClipboard)
                return SendViaClipboard(backspaces, replacement, vk, key.Scan, text);
            var inputs = new List<Input>();
            AddBackspaces(inputs, backspaces);
            AddText(inputs, replacement);
            if (vk != 0) AddVirtualKey(inputs, (ushort)vk, key.Scan); else AddText(inputs, text);
            return Send(inputs);
        }

        // Tính tiền tố chung để gửi số phím Backspace ít nhất khi tự sửa cụm từ (ví dụ "bổ xung" → chỉ xóa "xung").
        private bool SendMinimalReplacement(string original, string replacement, uint vk, uint scan, string text)
        {
            var a = Elements(original);
            var b = Elements(replacement);
            int common = 0;
            while (common < a.Count && common < b.Count && a[common] == b[common]) common++;
            string tail = String.Concat(b.Skip(common));
            var inputs = new List<Input>();
            AddBackspaces(inputs, a.Count - common);
            AddText(inputs, tail);
            if (vk != 0) AddVirtualKey(inputs, (ushort)vk, scan); else AddText(inputs, text);
            return Send(inputs);
        }

        private void ResetAtCaret()
        {
            engine.Reset();
            english.Length = 0;
            lastWord = "";
            justSpaced = false;
            undoShown = undoOriginal = null;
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
            string tail = String.Concat(b.Skip(common));
            int backspaces = a.Count - common;
            if (settings.UseClipboard && tail.Length > 0)
                return SendViaClipboard(backspaces, tail, 0, 0, null);
            var inputs = new List<Input>();
            AddBackspaces(inputs, backspaces);
            AddText(inputs, tail);
            return Send(inputs);
        }

        // Gửi văn bản qua Clipboard và TỰ ĐỘNG KHÔI PHỤC lại dữ liệu Clipboard cũ của người dùng sau 90ms.
        private bool SendViaClipboard(int backspaces, string text, uint vk, uint scan, string suffix)
        {
            try
            {
                if (dispatcher == null) return SendFallback(backspaces, text, vk, scan, suffix);
                dispatcher.Post(_ =>
                {
                    string previousText = null;
                    bool hadText = false;
                    try
                    {
                        if (System.Windows.Forms.Clipboard.ContainsText())
                        {
                            previousText = System.Windows.Forms.Clipboard.GetText();
                            hadText = true;
                        }
                        var bs = new List<Input>();
                        AddBackspaces(bs, backspaces);
                        if (bs.Count > 0) Send(bs);

                        System.Windows.Forms.Clipboard.SetDataObject(text, true, 3, 20);
                        var paste = new List<Input>
                        {
                            Key(0x11, 0x1D, 0), Key(0x56, 0x2F, 0), Key(0x56, 0x2F, 2), Key(0x11, 0x1D, 2)
                        };
                        if (vk != 0) AddVirtualKey(paste, (ushort)vk, scan);
                        else if (!String.IsNullOrEmpty(suffix)) AddText(paste, suffix);
                        Send(paste);

                        if (hadText && previousText != null)
                        {
                            var restoreTimer = new System.Windows.Forms.Timer { Interval = 90 };
                            restoreTimer.Tick += (s, e) =>
                            {
                                restoreTimer.Stop();
                                restoreTimer.Dispose();
                                try { System.Windows.Forms.Clipboard.SetDataObject(previousText, true, 2, 15); }
                                catch (Exception) { }
                            };
                            restoreTimer.Start();
                        }
                    }
                    catch (Exception) { }
                }, null);
                return true;
            }
            catch (Exception) { return SendFallback(backspaces, text, vk, scan, suffix); }
        }

        private bool SendFallback(int backspaces, string text, uint vk, uint scan, string suffix)
        {
            var inputs = new List<Input>();
            AddBackspaces(inputs, backspaces);
            AddText(inputs, text);
            if (vk != 0) AddVirtualKey(inputs, (ushort)vk, scan);
            else if (!String.IsNullOrEmpty(suffix)) AddText(inputs, suffix);
            return Send(inputs);
        }

        private static Input Key(ushort vk, ushort scan, uint flags)
        {
            return new Input { Type = 1, U = new InputUnion { Key = new KeyInput { Vk = vk, Scan = scan, Flags = flags, Extra = Tag } } };
        }

        private static void AddBackspaces(List<Input> list, int count)
        {
            // Dùng mã quét phần cứng 0x0E của phím Backspace để Electron/Game/Chromium không bỏ sót phím.
            for (int i = 0; i < count; i++)
            {
                list.Add(Key(0x08, 0x0E, 0));
                list.Add(Key(0x08, 0x0E, 2));
            }
        }

        private static void AddVirtualKey(List<Input> list, ushort vk, uint scan)
        {
            list.Add(Key(vk, (ushort)scan, 0));
            list.Add(Key(vk, (ushort)scan, 2));
        }

        // Hỗ trợ đầy đủ cả UTF-16 Surrogate Pairs (emoji, ký tự mở rộng) qua KEYEVENTF_UNICODE.
        private static void AddText(List<Input> list, string text)
        {
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r') { AddVirtualKey(list, 0x0D, 0x1C); if (i + 1 < text.Length && text[i + 1] == '\n') i++; continue; }
                if (c == '\n') { AddVirtualKey(list, 0x0D, 0x1C); continue; }
                if (c == '\t') { AddVirtualKey(list, 0x09, 0x0F); continue; }
                if (Char.IsHighSurrogate(c) && i + 1 < text.Length && Char.IsLowSurrogate(text[i + 1]))
                {
                    char low = text[++i];
                    list.Add(Key(0, c, 4));
                    list.Add(Key(0, low, 4));
                    list.Add(Key(0, c, 6));
                    list.Add(Key(0, low, 6));
                    continue;
                }
                list.Add(Key(0, c, 4));
                list.Add(Key(0, c, 6));
            }
        }

        private bool Send(List<Input> inputs)
        {
            if (inputs.Count == 0) return true;
            uint sent = SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf(typeof(Input)));
            if (sent == inputs.Count) return true;
            Diagnostics.Log(settings.DiagnosticLog, "SEND", "Partial/Failed sent=" + sent + "/" + inputs.Count + " app=" + currentApp);
            ResetAtCaret();
            bypass = true;
            return sent != 0;
        }
    }
}
