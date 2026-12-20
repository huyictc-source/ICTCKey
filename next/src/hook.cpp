#include "hook.h"
#include "normalize.h"

#include <windows.h>
#include <tlhelp32.h>
#include <cstring>
#include <cwctype>

namespace ictckey {

static constexpr UINT INJECTED_FLAG = 0x00000010;  // LLKHF_INJECTED / LLMHF_INJECTED
static constexpr ULONG_PTR INPUT_TAG = 0x49435443; // "ICTC"
static InputHook* g_hook = nullptr;

InputHook::InputHook(InputSettings& settings) : settings(&settings), vietnamese(settings.Vietnamese) {
    g_hook = this;
    Reload();
}

InputHook::~InputHook() {
    Stop();
    if (g_hook == this)
        g_hook = nullptr;
}

void InputHook::Reload() {
    engine.Method = (InputMethod)settings->Method;
    engine.ModernTone = settings->ModernTone;
    engine.AllowFreeLetters = settings->FreeLetters;
    engine.Decomposed = settings->Decomposed;
    engine.QuickTelex = settings->QuickTelex;
    wchar_t keys[TA_COUNT];
    for (int i = 0; i < TA_COUNT && i < (int)settings->TelexKeys.size(); i++)
        keys[i] = settings->TelexKeys[i];
    engine.SetTelexKeys(keys);
    english.clear();
    engine.Reset();
    bypass = false;
    currentExcluded = settings->IsExcluded(currentApp);
}

bool InputHook::Start() {
    if (Running())
        return true;
    HMODULE module = GetModuleHandleW(nullptr);
    keyHook = SetWindowsHookExW(WH_KEYBOARD_LL, KeyProc, module, 0);
    if (!keyHook)
        return false;
    mouseHook = SetWindowsHookExW(WH_MOUSE_LL, MouseProc, module, 0);
    if (!mouseHook) {
        UnhookWindowsHookEx(keyHook);
        keyHook = nullptr;
        return false;
    }
    engine.Reset();
    return true;
}

void InputHook::Stop() {
    if (keyHook)
        UnhookWindowsHookEx(keyHook);
    if (mouseHook)
        UnhookWindowsHookEx(mouseHook);
    keyHook = mouseHook = nullptr;
    engine.Reset();
    lastWindow = lastFocus = nullptr;
    armed = bypass = capsNext = sentenceEnd = false;
    shortcutDown = 0;
}

void InputHook::SetVietnamese(bool value) {
    if (vietnamese == value)
        return;
    vietnamese = value;
    settings->Vietnamese = value;
    engine.Reset();
    bypass = false;
    capsNext = false;
    if (settings->SmartSwitch && !currentApp.empty())
        settings->AppModes[currentApp] = value;
    if (settings->Beep)
        MessageBeep(MB_OK);
    if (OnModeChanged)
        OnModeChanged(true);
}

void InputHook::RequestReset() {
    ResetAtCaret();
}

// ---------- Hook procedures ----------

LRESULT CALLBACK InputHook::KeyProc(int code, WPARAM wParam, LPARAM lParam) {
    if (g_hook && code >= 0)
        return g_hook->HandleKey(code, wParam, lParam);
    return CallNextHookEx(nullptr, code, wParam, lParam);
}

LRESULT CALLBACK InputHook::MouseProc(int code, WPARAM wParam, LPARAM lParam) {
    if (g_hook && code >= 0)
        return g_hook->HandleMouse(code, wParam, lParam);
    return CallNextHookEx(nullptr, code, wParam, lParam);
}

LRESULT InputHook::HandleMouse(int code, WPARAM wParam, LPARAM lParam) {
    // WM_MOUSEMOVE=0x200, WM_*BUTTONDOWN=0x201/0x204/0x207/0x20A, WM_MOUSEWHEEL=0x20A...
    // C# reset khi: 0x201 (left down), 0x204 (right down), 0x207 (middle down), 0x20B (xbutton down)
    // và cả wheel 0x20A? C# dùng 0x201,0x204,0x207,0x20B — giữ nguyên.
    if (code >= 0) {
        WPARAM msg = wParam;
        if (msg == 0x201 || msg == 0x204 || msg == 0x207 || msg == 0x20B)
            ResetAtCaret();
    }
    return CallNextHookEx(mouseHook, code, wParam, lParam);
}

LRESULT InputHook::HandleKey(int code, WPARAM wParam, LPARAM lParam) {
    if (code < 0)
        return CallNextHookEx(keyHook, code, wParam, lParam);
    KbdHook key{};
    const KBDLLHOOKSTRUCT* k = (const KBDLLHOOKSTRUCT*)lParam;
    key.vk = k->vkCode;
    key.scan = k->scanCode;
    key.flags = k->flags;
    key.time = k->time;
    key.extra = k->dwExtraInfo;

    if (key.extra != INPUT_TAG) {
        if (key.flags & INJECTED_FLAG)
            ResetAtCaret();
        else {
            int result = Handle((int)wParam, key);
            if (result)
                return 1;
        }
    }
    return CallNextHookEx(keyHook, code, wParam, lParam);
}

static bool IsCtrlVk(UINT vk) {
    return vk == VK_LCONTROL || vk == VK_RCONTROL || vk == VK_CONTROL;
}
static bool IsShiftVk(UINT vk) {
    return vk == VK_LSHIFT || vk == VK_RSHIFT || vk == VK_SHIFT;
}
static bool IsAltVk(UINT vk) {
    return vk == VK_LMENU || vk == VK_RMENU || vk == VK_MENU;
}
static bool IsWinVk(UINT vk) {
    return vk == VK_LWIN || vk == VK_RWIN;
}

static bool IsAsciiLetterW(wchar_t c) {
    return (c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z');
}

// Giữ kiểu hoa/thường của mã vừa gõ cho nội dung gõ tắt (kiểu VKey MACRO_CASING):
// gõ IN HOA → body IN HOA; gõ Hoa → viết hoa chữ đầu body; còn lại → body nguyên bản.
static std::wstring MacroCase(const std::wstring& body, const std::wstring& typed) {
    if (body.empty() || typed.empty())
        return body;
    bool allUpper = true, firstUpper = false, seen = false;
    for (wchar_t c : typed) {
        if (!iswalnum(c))
            continue;
        if (!seen) {
            firstUpper = IsUpperChar(c) != 0;
            seen = true;
        }
        if (!IsUpperChar(c))
            allUpper = false;
    }
    if (!seen)
        return body;
    if (allUpper)
        return ToUpperVi(body);
    if (firstUpper) {
        std::wstring r = body;
        for (auto& c : r) {
            if (iswalpha(c)) {
                c = UpperChar(c);
                break;
            }
        }
        return r;
    }
    return body;
}

// Khi tắt tiếng Việt: chỉ theo dõi chữ cái/chữ số để mở rộng gõ tắt bằng Space.
bool InputHook::EnglishMacro(const KbdHook& key) {
    if (ctrl || alt || win) {
        english.clear();
        return false;
    }
    switch (key.vk) {
    case VK_BACK:
        if (!english.empty())
            english.pop_back();
        return false;
    case VK_SPACE: return ExpandEnglish(key);
    case VK_RETURN:
    case VK_TAB:
    case VK_ESCAPE:
    case VK_PRIOR:
    case VK_NEXT:
    case VK_END:
    case VK_HOME:
    case VK_LEFT:
    case VK_UP:
    case VK_RIGHT:
    case VK_DOWN:
    case VK_INSERT:
    case VK_DELETE:
    case VK_SNAPSHOT:
    case VK_OEM_MINUS:
    case VK_OEM_PERIOD: english.clear(); return false;
    }
    if (key.vk >= VK_F1 && key.vk <= VK_F24) {
        english.clear();
        return false;
    }
    wchar_t typed = Translate(key);
    if (IsAsciiLetterW(typed) || (typed >= L'0' && typed <= L'9')) {
        if (english.size() >= 64)
            english.clear();
        english += typed;
    } else {
        english.clear();
    }
    return false;
}

bool InputHook::ExpandEnglish(const KbdHook& key) {
    std::wstring word = english;
    std::wstring body;
    english.clear();
    auto it = settings->Macros.find(word);
    if (word.empty() || it == settings->Macros.end())
        return false;
    body = MacroCase(it->second, word);
    std::vector<INPUT> inputs;
    AddBackspaces(inputs, (int)TextElements(word).size());
    AddText(inputs, body);
    AddVirtualKey(inputs, (USHORT)key.vk, (USHORT)key.scan);
    return SendInputs(inputs);
}

// ---------- Ký hiệu nhanh ----------

static wchar_t FoldLowerW(wchar_t c) {
    return (wchar_t)towlower(c);
}

static bool SymEqFold(const std::wstring& a, const std::wstring& b) {
    if (a.size() != b.size())
        return false;
    for (size_t i = 0; i < a.size(); i++)
        if (FoldLowerW(a[i]) != FoldLowerW(b[i]))
            return false;
    return true;
}

// key bắt đầu bằng buf (không phân biệt hoa thường)?
static bool SymHasPrefix(const std::wstring& key, const std::wstring& buf) {
    if (buf.size() > key.size())
        return false;
    for (size_t i = 0; i < buf.size(); i++)
        if (FoldLowerW(key[i]) != FoldLowerW(buf[i]))
            return false;
    return true;
}

// Theo dõi chuỗi ký tự để thay bằng ký hiệu khi gõ xong (vd: "->" → "→").
// Trả true nếu đã thay thế (phím hiện tại bị nuốt). Ký tự đầu tiên của chuỗi
// phải là ký hiệu (không phải chữ/số) để tránh đụng engine gõ và VNI.
bool InputHook::SymbolKey(wchar_t typed) {
    if (!settings->SymbolsEnabled || settings->Symbols.empty()) {
        symBuf.clear();
        return false;
    }
    if (typed < 32 || typed == 127 || iswcntrl(typed)) {
        symBuf.clear();
        return false;
    }
    if (symBuf.empty() && iswalnum(typed))
        return false;
    std::wstring cand = symBuf + typed;
    if (cand.size() > 16) {
        symBuf.clear();
        return false;
    }
    for (const auto& kv : settings->Symbols) {
        if (SymEqFold(kv.first, cand)) {
            int bs = (int)TextElements(symBuf).size();
            ResetAtCaret(); // ký tự trong chuỗi có thể đã vào engine
            std::vector<INPUT> inputs;
            AddBackspaces(inputs, bs);
            AddText(inputs, kv.second);
            return SendInputs(inputs);
        }
    }
    for (const auto& kv : settings->Symbols) {
        if (SymHasPrefix(kv.first, cand)) {
            symBuf = cand;
            return false;
        }
    }
    symBuf.clear();
    return false;
}

bool InputHook::Handle(int message, const KbdHook& key) {
    bool down = (message == WM_KEYDOWN || message == WM_SYSKEYDOWN);
    UINT vk = key.vk;

    if (shortcutDown != 0 && vk == shortcutDown) {
        if (!down)
            shortcutDown = 0;
        return true;
    }

    if (IsCtrlVk(vk) || IsShiftVk(vk) || IsAltVk(vk) || IsWinVk(vk)) {
        if (IsCtrlVk(vk))
            ctrl = down;
        else if (IsShiftVk(vk))
            shift = down;
        else if (IsAltVk(vk))
            alt = down;
        else
            win = down;
        if (down)
            armed = settings->SwitchKey == 0 && settings->SwitchMods != 0 && Mods() == settings->SwitchMods;
        else if (armed) {
            armed = false;
            TrackForeground(true);
            SetVietnamese(!vietnamese);
        }
        return false;
    }
    if (!down)
        return false;
    armed = false;
    // Đồng bộ lại phím bổ trợ phòng khi bỏ lỡ sự kiện nhả phím.
    ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
    alt = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
    win = ((GetAsyncKeyState(VK_LWIN) | GetAsyncKeyState(VK_RWIN)) & 0x8000) != 0;
    shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;

    TrackForeground();
    int mods = Mods();
    if (settings->SwitchKey != 0 && vk == (UINT)settings->SwitchKey && mods == settings->SwitchMods) {
        shortcutDown = vk;
        SetVietnamese(!vietnamese);
        return true;
    }
    if (settings->ConvertEnabled && settings->ConvertKey != 0 && vk == (UINT)settings->ConvertKey &&
        mods == settings->ConvertMods) {
        shortcutDown = vk;
        if (OnConvert)
            OnConvert();
        return true;
    }
    if (currentExcluded || foregroundThread == 0 ||
        (focusIsEdit && (GetWindowLongW(lastFocus, GWL_STYLE) & 0x20) != 0)) {
        ResetAtCaret();
        return false;
    }
    if (!vietnamese) {
        wchar_t t = Translate(key);
        if (t != L'\0' && SymbolKey(t))
            return true;
        return settings->MacroEnabled && settings->MacroInEnglish && EnglishMacro(key);
    }
    if (settings->OffNonUs && !IsUsLayout()) {
        ResetAtCaret();
        return false;
    }
    if (ctrl || alt || win) {
        ResetAtCaret();
        return false;
    }

    switch (vk) {
    case VK_BACK: return Backspace();
    case VK_SPACE: return Boundary(key, VK_SPACE, L" ");
    case VK_RETURN: return Boundary(key, VK_RETURN, L"\r");
    case VK_TAB: return Boundary(key, VK_TAB, L"\t");
    case VK_ESCAPE:
    case VK_PRIOR:
    case VK_NEXT:
    case VK_END:
    case VK_HOME:
    case VK_LEFT:
    case VK_UP:
    case VK_RIGHT:
    case VK_DOWN:
    case VK_INSERT:
    case VK_DELETE:
    case VK_SNAPSHOT: ResetAtCaret(); return false;
    }
    if (vk >= VK_F1 && vk <= VK_F24) {
        ResetAtCaret();
        return false;
    }

    wchar_t typed = Translate(key);
    if (typed == L'\0') {
        ResetAtCaret();
        return false;
    }
    if (SymbolKey(typed))
        return true;
    if (IsAsciiLetterW(typed) ||
        (engine.Method == InputMethod::Vni && typed >= L'0' && typed <= L'9' && !engine.Empty()))
        return Letter(typed);
    if (IsLetter(typed) || IsDigit(typed)) {
        bypass = true;
        engine.Reset();
        capsNext = false;
        sentenceEnd = false;
        return false;
    }
    return Boundary(key, 0, std::wstring(1, typed));
}

bool InputHook::IsUsLayout() const {
    HKL layout = GetKeyboardLayout(foregroundThread);
    return LOWORD((uintptr_t)layout) == 0x0409;
}

wchar_t InputHook::Translate(const KbdHook& key) {
    memset(translateState, 0, sizeof(translateState));
    translateState[VK_SHIFT] = shift ? 0x80 : 0x00;
    translateState[VK_CAPITAL] = (BYTE)(GetKeyState(VK_CAPITAL) & 1);
    translateState[VK_NUMLOCK] = (BYTE)(GetKeyState(VK_NUMLOCK) & 1);
    HKL layout = GetKeyboardLayout(foregroundThread);
    wchar_t buf[8];
    int count = ToUnicodeEx(key.vk, key.scan, translateState, buf, 8, 4, layout);
    return count == 1 ? buf[0] : L'\0';
}

void InputHook::TrackForeground(bool force) {
    // Chỉ hỏi Windows tối đa ~25 lần/giây: GetForegroundWindow + GetGUIThreadInfo
    // là syscall, gọi mỗi phím là lãng phí trên hot path.
    ULONGLONG now = GetTickCount64();
    if (!force && now - fgTick < 40)
        return;
    fgTick = now;
    HWND window = GetForegroundWindow();
    DWORD pid = 0;
    foregroundThread = window ? GetWindowThreadProcessId(window, &pid) : 0;
    GUITHREADINFO info{};
    info.cbSize = sizeof(info);
    HWND focus = (foregroundThread && GetGUIThreadInfo(foregroundThread, &info)) ? info.hwndFocus : nullptr;
    if (focus != lastFocus) {
        lastFocus = focus;
        ResetAtCaret();
        wchar_t cls[64]{};
        focusIsEdit = false;
        if (focus && GetClassNameW(focus, cls, 64) > 0) {
            for (wchar_t* p = cls; *p; p++)
                *p = (wchar_t)towlower(*p);
            focusIsEdit = wcsstr(cls, L"edit") != nullptr;
        }
    }
    if (window == lastWindow)
        return;
    lastWindow = window;
    ResetAtCaret();
    std::wstring name;
    if (pid) {
        HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap != INVALID_HANDLE_VALUE) {
            PROCESSENTRY32W pe{};
            pe.dwSize = sizeof(pe);
            if (Process32FirstW(snap, &pe)) {
                do {
                    if (pe.th32ProcessID == pid) {
                        name = pe.szExeFile;
                        break;
                    }
                } while (Process32NextW(snap, &pe));
            }
            CloseHandle(snap);
        }
        if (!name.empty() && name.size() > 4 && _wcsicmp(name.c_str() + name.size() - 4, L".exe") == 0)
            name.resize(name.size() - 4);
    }
    currentApp = name;
    currentExcluded = settings->IsExcluded(name);
    auto it =
        settings->SmartSwitch && !name.empty() ? settings->AppModes.find(name) : settings->AppModes.end();
    if (it != settings->AppModes.end() && it->second != vietnamese) {
        vietnamese = it->second;
        settings->Vietnamese = it->second;
        if (OnModeChanged)
            OnModeChanged(false);
    }
}

bool InputHook::Letter(wchar_t typed) {
    if (bypass)
        return false;
    if (engine.Length() >= 64) {
        ResetAtCaret();
        bypass = true;
        return false;
    }
    wchar_t use = typed;
    if (settings->AutoCaps && capsNext && engine.Empty() && iswlower(typed))
        use = (wchar_t)towupper(typed);
    capsNext = false;
    sentenceEnd = false;
    std::wstring before = engine.Shown;
    engine.Feed(use);
    std::wstring after = engine.Shown;
    if (after == before + typed)
        return false;
    return SendDiff(before, after);
}

bool InputHook::Backspace() {
    symBuf.clear();
    if (engine.Empty() || bypass) {
        if (bypass)
            bypass = false;
        return false;
    }
    std::wstring before = engine.Shown;
    engine.Backspace();
    return SendDiff(before, engine.Shown);
}

// Mở rộng mã gõ tắt bằng Space; các dấu phân cách khác chỉ kết thúc âm tiết.
bool InputHook::Boundary(const KbdHook& key, UINT vk, const std::wstring& text) {
    // vk==0: ký tự dấu câu thường — giữ symBuf để chuỗi ký hiệu (vd "...") tích lũy được.
    if (vk != 0)
        symBuf.clear();
    bool hasReplacement = false;
    std::wstring replacement;
    std::wstring shown = engine.Shown;
    if (!engine.Empty() && !bypass) {
        if (vk == VK_SPACE && settings->MacroEnabled) {
            auto it1 = settings->Macros.find(engine.Raw);
            auto it2 = settings->Macros.find(shown);
            if (it1 != settings->Macros.end()) {
                replacement = MacroCase(it1->second, engine.Raw);
                hasReplacement = true;
            } else if (it2 != settings->Macros.end()) {
                replacement = MacroCase(it2->second, shown);
                hasReplacement = true;
            }
        }
        if (!hasReplacement && settings->SpellRestore && shown != engine.Raw && !engine.IsValidSyllable())
            replacement = engine.Raw, hasReplacement = true;
    }
    engine.Reset();
    bypass = false;
    UpdateSentence(vk, text);
    if (!hasReplacement)
        return false;
    std::vector<INPUT> inputs;
    AddBackspaces(inputs, (int)TextElements(shown).size());
    AddText(inputs, replacement);
    if (vk != 0)
        AddVirtualKey(inputs, (USHORT)vk, (USHORT)key.scan);
    else
        AddText(inputs, text);
    return SendInputs(inputs);
}

void InputHook::ResetAtCaret() {
    engine.Reset();
    english.clear();
    symBuf.clear();
    bypass = capsNext = sentenceEnd = false;
}

void InputHook::UpdateSentence(UINT vk, const std::wstring& text) {
    if (vk == VK_RETURN) {
        capsNext = true;
        sentenceEnd = false;
        return;
    }
    if (vk == VK_SPACE || vk == VK_TAB) {
        if (sentenceEnd)
            capsNext = true;
        return;
    }
    sentenceEnd = text == L"." || text == L"?" || text == L"!";
    if (!sentenceEnd)
        capsNext = false;
}

bool InputHook::SendDiff(const std::wstring& before, const std::wstring& after) {
    auto a = TextElements(before);
    auto b = TextElements(after);
    size_t common = 0;
    while (common < a.size() && common < b.size() && a[common] == b[common])
        common++;
    std::vector<INPUT> inputs;
    AddBackspaces(inputs, (int)(a.size() - common));
    std::wstring tail;
    for (size_t i = common; i < b.size(); i++)
        tail += b[i];
    AddText(inputs, tail);
    return SendInputs(inputs);
}

// ---------- SendInput ----------

static INPUT KeyInput(USHORT vk, USHORT scan, DWORD flags) {
    INPUT in{};
    in.type = INPUT_KEYBOARD;
    in.ki.wVk = vk;
    in.ki.wScan = scan;
    in.ki.dwFlags = flags;
    in.ki.dwExtraInfo = INPUT_TAG;
    return in;
}

void InputHook::AddBackspaces(std::vector<INPUT>& list, int count) {
    for (int i = 0; i < count; i++) {
        list.push_back(KeyInput(VK_BACK, 0, 0));
        list.push_back(KeyInput(VK_BACK, 0, KEYEVENTF_KEYUP));
    }
}

void InputHook::AddVirtualKey(std::vector<INPUT>& list, USHORT vk, USHORT scan) {
    list.push_back(KeyInput(vk, scan, 0));
    list.push_back(KeyInput(vk, scan, KEYEVENTF_KEYUP));
}

void InputHook::AddText(std::vector<INPUT>& list, const std::wstring& text) {
    for (size_t i = 0; i < text.size(); i++) {
        wchar_t c = text[i];
        if (c == L'\r') {
            AddVirtualKey(list, VK_RETURN, 0);
            if (i + 1 < text.size() && text[i + 1] == L'\n')
                i++;
            continue;
        }
        if (c == L'\n') {
            AddVirtualKey(list, VK_RETURN, 0);
            continue;
        }
        if (c == L'\t') {
            AddVirtualKey(list, VK_TAB, 0);
            continue;
        }
        list.push_back(KeyInput(0, (USHORT)c, KEYEVENTF_UNICODE));
        list.push_back(KeyInput(0, (USHORT)c, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
    }
}

bool InputHook::SendInputs(const std::vector<INPUT>& inputs) {
    if (inputs.empty())
        return true;
    UINT sent = SendInput((UINT)inputs.size(), const_cast<INPUT*>(inputs.data()), sizeof(INPUT));
    if (sent == inputs.size())
        return true;
    ResetAtCaret();
    bypass = true;
    return sent != 0;
}

} // namespace ictckey
