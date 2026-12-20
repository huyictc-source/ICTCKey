#pragma once
#include <map>
#include <string>
#include <vector>

namespace ictckey {

struct CaseInsensitiveLess {
    bool operator()(const std::wstring& a, const std::wstring& b) const;
};

// Cấu hình bộ gõ, lưu trong %LOCALAPPDATA%\ICTC\ICTCKey\settings.json.
struct InputSettings {
    int Method = 0; // 0 Telex, 1 VNI, 2 Telex đơn giản
    bool ModernTone = true;
    bool SpellRestore = true;
    bool AutoCaps = false;
    bool SmartSwitch = false;
    bool FreeLetters = false;
    bool Decomposed = false;
    bool MacroEnabled = true;
    bool QuickTelex = false;
    bool MacroInEnglish = false;
    bool OffNonUs = false;
    bool Vietnamese = true;
    bool EngineOn = true;
    bool StartMinimized = false;
    bool CloseToTray = true;
    bool Beep = false;
    int SwitchMods = 3; // bitmask: 1 Ctrl, 2 Shift, 4 Alt, 8 Win
    int SwitchKey = 0;  // VK code, 0 = chỉ tổ hợp modifier
    bool ConvertEnabled = true;
    int ConvertMods = 3;
    int ConvertKey = 0x75;                      // 'U'
    int ConvertMode = 0;                        // 0..6, xem convert.h
    int ThemeMode = 0;                          // 0 hệ thống, 1 sáng, 2 tối
    int WinX = 0, WinY = 0, WinW = 0, WinH = 0; // vị trí cửa sổ (0 = chưa lưu)
    std::wstring Excluded;
    std::map<std::wstring, bool, CaseInsensitiveLess> AppModes;
    std::map<std::wstring, std::wstring> Macros; // phân biệt hoa thường
    std::vector<wchar_t> TelexKeys = {L'z', L's', L'f', L'r', L'x', L'j',
                                      L'a', L'e', L'o', L'w', L'd'}; // 11 tác vụ Telex (TA_* trong engine.h)
    bool SymbolsEnabled = true;                                      // ký hiệu nhanh
    std::map<std::wstring, std::wstring, CaseInsensitiveLess> Symbols;
    std::vector<std::wstring> UserWords;                            // từ điển cá nhân cho rà soát
    std::vector<std::pair<std::wstring, std::wstring>> ClipHistory; // {gốc, kết quả} chuyển mã

    InputSettings();

    static std::wstring FilePath();
    void Load();
    void Save() const;
    bool IsExcluded(const std::wstring& exe) const;
};

// Ký hiệu nhanh mặc định (dùng khi settings.json chưa có mục Symbols).
std::map<std::wstring, std::wstring, CaseInsensitiveLess> DefaultSymbols();

// Đọc/ghi registry Run key (HKCU\...\Run\ICTCKey).
bool GetRunAtStartup();
void SetRunAtStartup(bool enabled, const std::wstring& exePath);

} // namespace ictckey
