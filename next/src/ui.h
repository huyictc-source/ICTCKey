#pragma once
#include "hook.h"
#include "settings.h"

#include <windows.h>
#include <functional>
#include <string>

namespace ictckey {

// Ngữ cảnh chia sẻ giữa cửa sổ cài đặt, khay hệ thống và bộ gõ.
struct AppContext {
    InputSettings settings;
    InputHook* hook = nullptr;           // nullptr khi --check-ui
    HWND mainWindow = nullptr;
    bool engineRunning = false;
    std::wstring exePath;
    std::function<void()> OnSettingsSaved;   // lưu settings.json + hook.Reload()
    std::function<void()> OnEngineToggled;   // bật/tắt bộ gõ
    std::function<bool()> ConvertClipboard; // chuyển mã clipboard
};

// Cửa sổ cài đặt kiểu EVKey: nav trái + trang nội dung.
void ShowSettingsWindow(AppContext& ctx);
void HideSettingsWindow();
void RefreshTrayState(AppContext& ctx);

// Khay hệ thống.
void CreateTray(AppContext& ctx);
void DestroyTray();
void UpdateTray(AppContext& ctx);

// Icon trạng thái: 0 xám (tắt), 1 vàng (Anh), 2 xanh (Việt).
HICON StateIcon(int state);
HICON AppIcon();

// Balloon tip ở khay hệ thống.
void TrayBalloon(const wchar_t* title, const wchar_t* text);

// Đăng ký/huỷ hotkey toàn cục không dùng — bộ gõ tự bắt trong hook.

// Chuyển mã clipboard theo ConvertMode hiện tại. Trả false nếu clipboard không có text.
bool ConvertClipboardText(const InputSettings& settings, int mode);

} // namespace ictckey
