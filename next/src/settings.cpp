#include "settings.h"
#include "json.h"

#include <windows.h>
#include <cwctype>
#include <cwchar>
#include <algorithm>

namespace ictckey {

bool CaseInsensitiveLess::operator()(const std::wstring& a, const std::wstring& b) const {
    return CompareStringOrdinal(a.c_str(), (int)a.size(), b.c_str(), (int)b.size(), TRUE) == CSTR_LESS_THAN;
}

InputSettings::InputSettings() = default;

std::map<std::wstring, std::wstring, CaseInsensitiveLess> DefaultSymbols() {
    return {
        {L"->", L"→"},  {L"<-", L"←"},    {L"=>", L"⇒"},  {L"=<", L"⇐"},  {L"<->", L"↔"},  {L"...", L"…"},
        {L"..", L"…"},  {L"!=", L"≠"},    {L"<=", L"≤"},  {L">=", L"≥"},  {L"+-", L"±"},   {L"~=", L"≈"},
        {L"--", L"—"},  {L"==", L"≡"},    {L"(c)", L"©"}, {L"(r)", L"®"}, {L"(tm)", L"™"}, {L"(e)", L"€"},
        {L"(p)", L"§"}, {L"(deg)", L"°"}, {L"//", L"∕"},  {L"**", L"∗"},
    };
}

std::wstring InputSettings::FilePath() {
    wchar_t buf[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"LOCALAPPDATA", buf, MAX_PATH);
    std::wstring base =
        (n > 0 && n < MAX_PATH) ? std::wstring(buf, n) : std::wstring(L"C:\\Users\\Public\\AppData\\Local");
    return base + L"\\ICTC\\ICTCKey\\settings.json";
}

static std::wstring ReadFileUtf8(const std::wstring& path) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
        return L"";
    LARGE_INTEGER size{};
    if (!GetFileSizeEx(h, &size) || size.QuadPart > 4 * 1024 * 1024) {
        CloseHandle(h);
        return L"";
    }
    std::string bytes((size_t)size.QuadPart, '\0');
    DWORD read = 0;
    BOOL ok = bytes.empty() || ReadFile(h, bytes.data(), (DWORD)bytes.size(), &read, nullptr);
    CloseHandle(h);
    if (!ok)
        return L"";
    int wlen = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), nullptr, 0);
    if (wlen <= 0)
        return L"";
    std::wstring out((size_t)wlen, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), out.data(), wlen);
    return out;
}

static bool WriteFileUtf8(const std::wstring& path, const std::wstring& text) {
    int len = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), nullptr, 0, nullptr, nullptr);
    std::string bytes((size_t)len, '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), bytes.data(), len, nullptr, nullptr);
    // Ghi atomic: file tạm rồi MoveFileEx thay thế.
    std::wstring tmp = path + L".tmp";
    HANDLE h =
        CreateFileW(tmp.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
        return false;
    DWORD written = 0;
    BOOL ok = bytes.empty() || WriteFile(h, bytes.data(), (DWORD)bytes.size(), &written, nullptr);
    CloseHandle(h);
    if (!ok) {
        DeleteFileW(tmp.c_str());
        return false;
    }
    return MoveFileExW(tmp.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH) != 0;
}

static bool BoolOf(const JsonValue* v, bool fallback) {
    return v && v->type == JsonValue::Bool ? v->boolean : fallback;
}
static int IntOf(const JsonValue* v, int fallback) {
    return v && v->type == JsonValue::Number ? (int)v->number : fallback;
}
static std::wstring StrOf(const JsonValue* v, const wchar_t* fallback) {
    return v && v->type == JsonValue::String ? v->string : std::wstring(fallback);
}

void InputSettings::Load() {
    *this = InputSettings();
    std::wstring path = FilePath();
    std::wstring text = ReadFileUtf8(path);
    if (text.empty())
        return;
    JsonValue root;
    if (!JsonParse(text, root) || !root.IsObject())
        return;

    Method = std::max(0, std::min(2, IntOf(root.Find(L"Method"), Method)));
    ModernTone = BoolOf(root.Find(L"ModernTone"), ModernTone);
    SpellRestore = BoolOf(root.Find(L"SpellRestore"), SpellRestore);
    AutoCaps = BoolOf(root.Find(L"AutoCaps"), AutoCaps);
    SmartSwitch = BoolOf(root.Find(L"SmartSwitch"), SmartSwitch);
    FreeLetters = BoolOf(root.Find(L"FreeLetters"), FreeLetters);
    Decomposed = BoolOf(root.Find(L"Decomposed"), Decomposed);
    MacroEnabled = BoolOf(root.Find(L"MacroEnabled"), MacroEnabled);
    QuickTelex = BoolOf(root.Find(L"QuickTelex"), QuickTelex);
    MacroInEnglish = BoolOf(root.Find(L"MacroInEnglish"), MacroInEnglish);
    OffNonUs = BoolOf(root.Find(L"OffNonUs"), OffNonUs);
    Vietnamese = BoolOf(root.Find(L"Vietnamese"), Vietnamese);
    EngineOn = BoolOf(root.Find(L"EngineOn"), EngineOn);
    StartMinimized = BoolOf(root.Find(L"StartMinimized"), StartMinimized);
    CloseToTray = BoolOf(root.Find(L"CloseToTray"), CloseToTray);
    Beep = BoolOf(root.Find(L"Beep"), Beep);
    SwitchMods = IntOf(root.Find(L"SwitchMods"), SwitchMods) & 15;
    SwitchKey = IntOf(root.Find(L"SwitchKey"), SwitchKey);
    ConvertEnabled = BoolOf(root.Find(L"ConvertEnabled"), ConvertEnabled);
    ConvertMods = IntOf(root.Find(L"ConvertMods"), ConvertMods) & 15;
    ConvertKey = IntOf(root.Find(L"ConvertKey"), ConvertKey);
    ConvertMode = std::max(0, std::min(6, IntOf(root.Find(L"ConvertMode"), ConvertMode)));
    ThemeMode = std::max(0, std::min(2, IntOf(root.Find(L"ThemeMode"), ThemeMode)));
    WinX = IntOf(root.Find(L"WinX"), 0);
    WinY = IntOf(root.Find(L"WinY"), 0);
    WinW = IntOf(root.Find(L"WinW"), 0);
    WinH = IntOf(root.Find(L"WinH"), 0);
    Excluded = StrOf(root.Find(L"Excluded"), L"");
    SymbolsEnabled = BoolOf(root.Find(L"SymbolsEnabled"), SymbolsEnabled);
    if (const JsonValue* keys = root.Find(L"TelexKeys")) {
        if (keys->type == JsonValue::Array && keys->array.size() == 11) {
            std::vector<wchar_t> v;
            for (auto& k : keys->array)
                if (k.type == JsonValue::String && k.string.size() == 1)
                    v.push_back(k.string[0]);
            if (v.size() == 11)
                TelexKeys = v;
        }
    }

    if (const JsonValue* symbols = root.Find(L"Symbols")) {
        if (symbols->IsObject()) {
            for (const auto& kv : symbols->object) {
                if (kv.second.type == JsonValue::String && !kv.first.empty() && kv.first.size() <= 32)
                    Symbols[kv.first] = kv.second.string;
            }
        }
    } else {
        Symbols = DefaultSymbols();
    }
    if (const JsonValue* words = root.Find(L"UserWords")) {
        if (words->type == JsonValue::Array) {
            for (const auto& w : words->array) {
                if (w.type == JsonValue::String && !w.string.empty() && w.string.size() <= 128)
                    UserWords.push_back(w.string);
            }
        }
    }

    if (const JsonValue* hist = root.Find(L"ClipHistory")) {
        if (hist->type == JsonValue::Array) {
            for (const auto& e : hist->array) {
                if (e.IsObject()) {
                    std::wstring in = StrOf(e.Find(L"in"), L"");
                    std::wstring out = StrOf(e.Find(L"out"), L"");
                    if (!out.empty() && in.size() <= 8192 && out.size() <= 8192)
                        ClipHistory.push_back({in, out});
                }
            }
            if (ClipHistory.size() > 10)
                ClipHistory.resize(10);
        }
    }
    if (const JsonValue* modes = root.Find(L"AppModes")) {
        if (modes->IsObject()) {
            for (const auto& kv : modes->object) {
                if (kv.second.type == JsonValue::Bool)
                    AppModes[kv.first] = kv.second.boolean;
            }
        }
    }
    if (const JsonValue* macros = root.Find(L"Macros")) {
        if (macros->IsObject()) {
            for (const auto& kv : macros->object) {
                if (kv.second.type == JsonValue::String && kv.second.string.size() <= 4096)
                    Macros[kv.first] = kv.second.string;
            }
        }
    }
}

void InputSettings::Save() const {
    JsonValue root;
    root.type = JsonValue::Object;
    auto setBool = [&](const wchar_t* k, bool v) {
        JsonValue j;
        j.type = JsonValue::Bool;
        j.boolean = v;
        root.object[k] = j;
    };
    auto setInt = [&](const wchar_t* k, int v) {
        JsonValue j;
        j.type = JsonValue::Number;
        j.number = v;
        root.object[k] = j;
    };
    auto setStr = [&](const wchar_t* k, const std::wstring& v) {
        JsonValue j;
        j.type = JsonValue::String;
        j.string = v;
        root.object[k] = j;
    };

    setInt(L"Method", Method);
    setBool(L"ModernTone", ModernTone);
    setBool(L"SpellRestore", SpellRestore);
    setBool(L"AutoCaps", AutoCaps);
    setBool(L"SmartSwitch", SmartSwitch);
    setBool(L"FreeLetters", FreeLetters);
    setBool(L"Decomposed", Decomposed);
    setBool(L"MacroEnabled", MacroEnabled);
    setBool(L"QuickTelex", QuickTelex);
    setBool(L"MacroInEnglish", MacroInEnglish);
    setBool(L"OffNonUs", OffNonUs);
    setBool(L"Vietnamese", Vietnamese);
    setBool(L"EngineOn", EngineOn);
    setBool(L"StartMinimized", StartMinimized);
    setBool(L"CloseToTray", CloseToTray);
    setBool(L"Beep", Beep);
    setInt(L"SwitchMods", SwitchMods);
    setInt(L"SwitchKey", SwitchKey);
    setBool(L"ConvertEnabled", ConvertEnabled);
    setInt(L"ConvertMods", ConvertMods);
    setInt(L"ConvertKey", ConvertKey);
    setInt(L"ConvertMode", ConvertMode);
    setInt(L"ThemeMode", ThemeMode);
    setInt(L"WinX", WinX);
    setInt(L"WinY", WinY);
    setInt(L"WinW", WinW);
    setInt(L"WinH", WinH);
    setStr(L"Excluded", Excluded);
    setBool(L"SymbolsEnabled", SymbolsEnabled);
    {
        JsonValue keys;
        keys.type = JsonValue::Array;
        for (wchar_t k : TelexKeys) {
            JsonValue j;
            j.type = JsonValue::String;
            j.string = std::wstring(1, k);
            keys.array.push_back(j);
        }
        root.object[L"TelexKeys"] = keys;
    }

    JsonValue modes;
    modes.type = JsonValue::Object;
    for (const auto& kv : AppModes) {
        JsonValue j;
        j.type = JsonValue::Bool;
        j.boolean = kv.second;
        modes.object[kv.first] = j;
    }
    root.object[L"AppModes"] = modes;

    JsonValue macros;
    macros.type = JsonValue::Object;
    for (const auto& kv : Macros) {
        JsonValue j;
        j.type = JsonValue::String;
        j.string = kv.second;
        macros.object[kv.first] = j;
    }
    root.object[L"Macros"] = macros;

    JsonValue symbols;
    symbols.type = JsonValue::Object;
    for (const auto& kv : Symbols) {
        JsonValue j;
        j.type = JsonValue::String;
        j.string = kv.second;
        symbols.object[kv.first] = j;
    }
    root.object[L"Symbols"] = symbols;

    JsonValue words;
    words.type = JsonValue::Array;
    for (const auto& w : UserWords) {
        JsonValue j;
        j.type = JsonValue::String;
        j.string = w;
        words.array.push_back(j);
    }
    root.object[L"UserWords"] = words;

    JsonValue hist;
    hist.type = JsonValue::Array;
    for (auto& e : ClipHistory) {
        JsonValue j;
        j.type = JsonValue::Object;
        JsonValue ji;
        ji.type = JsonValue::String;
        ji.string = e.first;
        j.object[L"in"] = ji;
        JsonValue jo;
        jo.type = JsonValue::String;
        jo.string = e.second;
        j.object[L"out"] = jo;
        hist.array.push_back(j);
    }
    root.object[L"ClipHistory"] = hist;

    std::wstring path = FilePath();
    size_t slash = path.find_last_of(L"\\/");
    if (slash != std::wstring::npos) {
        std::wstring dir = path.substr(0, slash);
        CreateDirectoryW(dir.substr(0, dir.find_last_of(L"\\/")).c_str(), nullptr);
        CreateDirectoryW(dir.c_str(), nullptr);
    }
    WriteFileUtf8(path, JsonWrite(root, true));
}

bool InputSettings::IsExcluded(const std::wstring& exe) const {
    if (exe.empty() || Excluded.find_first_not_of(L" \t\r\n,") == std::wstring::npos)
        return false;
    std::wstring hay = exe;
    std::transform(hay.begin(), hay.end(), hay.begin(), ::towlower);
    size_t pos = 0;
    while (pos <= Excluded.size()) {
        size_t end = Excluded.find_first_of(L",;\r\n \t", pos);
        if (end == std::wstring::npos)
            end = Excluded.size();
        std::wstring part = Excluded.substr(pos, end - pos);
        while (!part.empty() && (part.back() == L' ' || part.back() == L'\t'))
            part.pop_back();
        if (!part.empty()) {
            size_t b = part.find_first_not_of(L" \t");
            if (b != std::wstring::npos)
                part = part.substr(b);
            if (part.size() > 4 && _wcsicmp(part.c_str() + part.size() - 4, L".exe") == 0)
                part.resize(part.size() - 4);
            std::wstring lower = part;
            std::transform(lower.begin(), lower.end(), lower.begin(), ::towlower);
            if (lower == hay)
                return true;
        }
        if (end >= Excluded.size())
            break;
        pos = end + 1;
    }
    return false;
}

static const wchar_t* RunKeyPath = L"Software\\Microsoft\\Windows\\CurrentVersion\\Run";

bool GetRunAtStartup() {
    HKEY key;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, RunKeyPath, 0, KEY_READ, &key) != ERROR_SUCCESS)
        return false;
    bool found = RegQueryValueExW(key, L"ICTCKey", nullptr, nullptr, nullptr, nullptr) == ERROR_SUCCESS;
    RegCloseKey(key);
    return found;
}

void SetRunAtStartup(bool enabled, const std::wstring& exePath) {
    HKEY key;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, RunKeyPath, 0, nullptr, 0, KEY_WRITE, nullptr, &key, nullptr) !=
        ERROR_SUCCESS)
        return;
    if (enabled) {
        std::wstring value = L"\"" + exePath + L"\" --tray";
        RegSetValueExW(key, L"ICTCKey", 0, REG_SZ, (const BYTE*)value.c_str(),
                       (DWORD)((value.size() + 1) * sizeof(wchar_t)));
    } else {
        RegDeleteValueW(key, L"ICTCKey");
    }
    RegCloseKey(key);
}

} // namespace ictckey
