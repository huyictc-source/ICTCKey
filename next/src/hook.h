#pragma once
#include <windows.h>
#include "engine.h"
#include "settings.h"

#include <functional>
#include <string>
#include <vector>

namespace ictckey {

// Bộ gõ tích hợp: hook bàn phím + chuột mức thấp, biến đổi qua VietEngine
// rồi gửi lại bằng SendInput. Chạy trên thread có message loop.
class InputHook {
public:
    explicit InputHook(InputSettings& settings);
    ~InputHook();

    void Reload();
    bool Start();
    void Stop();
    bool Running() const { return keyHook != nullptr; }
    bool Vietnamese() const { return vietnamese; }
    const std::wstring& CurrentApp() const { return currentApp; }
    void SetVietnamese(bool value);
    void Toggle() { SetVietnamese(!vietnamese); }
    void RequestReset();

    // Được gọi trên thread hook khi nhấn phím tắt chuyển mã.
    std::function<void()> OnConvert;
    // Được gọi (có thể trên thread khác) khi trạng thái Việt/Anh đổi.
    std::function<void(bool userChange)> OnModeChanged;

private:
    struct KbdHook {
        UINT vk;
        UINT scan;
        DWORD flags;
        DWORD time;
        ULONG_PTR extra;
    };
    struct MouseHook {
        POINT pt;
        DWORD mouseData;
        DWORD flags;
        DWORD time;
        ULONG_PTR extra;
    };

    InputSettings* settings;
    VietEngine engine;
    HHOOK keyHook = nullptr;
    HHOOK mouseHook = nullptr;
    bool vietnamese;
    bool ctrl = false, shift = false, alt = false, win = false, armed = false;
    bool bypass = false, capsNext = false, sentenceEnd = false;
    HWND lastWindow = nullptr;
    HWND lastFocus = nullptr;
    UINT shortcutDown = 0;
    std::wstring currentApp;
    bool currentExcluded = false;
    DWORD foregroundThread = 0;
    ULONGLONG fgTick = 0;      // throttle TrackForeground (~40ms) trên hot path phím
    bool focusIsEdit = false;
    std::wstring english;
    std::wstring symBuf;   // bộ đệm chuỗi ký hiệu đang gõ
    BYTE translateState[256]{};

    static LRESULT CALLBACK KeyProc(int code, WPARAM wParam, LPARAM lParam);
    static LRESULT CALLBACK MouseProc(int code, WPARAM wParam, LPARAM lParam);
    LRESULT HandleKey(int code, WPARAM wParam, LPARAM lParam);
    LRESULT HandleMouse(int code, WPARAM wParam, LPARAM lParam);

    int Mods() const { return (ctrl ? 1 : 0) | (shift ? 2 : 0) | (alt ? 4 : 0) | (win ? 8 : 0); }
    bool IsUsLayout() const;
    bool EnglishMacro(const KbdHook& key);
    bool ExpandEnglish(const KbdHook& key);
    bool SymbolKey(wchar_t typed);
    bool Handle(int message, const KbdHook& key);
    wchar_t Translate(const KbdHook& key);
    void TrackForeground(bool force = false);
    bool Letter(wchar_t typed);
    bool Backspace();
    bool Boundary(const KbdHook& key, UINT vk, const std::wstring& text);
    void ResetAtCaret();
    void UpdateSentence(UINT vk, const std::wstring& text);
    bool SendDiff(const std::wstring& before, const std::wstring& after);

    bool SendInputs(const std::vector<INPUT>& inputs);
    static void AddBackspaces(std::vector<INPUT>& list, int count);
    static void AddVirtualKey(std::vector<INPUT>& list, USHORT vk, USHORT scan);
    static void AddText(std::vector<INPUT>& list, const std::wstring& text);
};

} // namespace ictckey
