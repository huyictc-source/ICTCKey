#include "ui.h"
#include "ui_internal.h"
#include "hook.h"
#include "settings.h"
#include "manifest_embed.h"

#include <windows.h>
#include <cstdio>
#include <cstring>

namespace ictckey {

static std::wstring ExePath() {
    wchar_t buf[MAX_PATH];
    GetModuleFileNameW(nullptr, buf, MAX_PATH);
    return buf;
}
} // namespace ictckey

using namespace ictckey;

// Ghi manifest ra file tạm và kích hoạt activation context
// (comctl32 v6 + PerMonitorV2) trước khi tạo cửa sổ.
static HANDLE ActivateAppManifest() {
    wchar_t tempDir[MAX_PATH];
    if (!GetTempPathW(MAX_PATH, tempDir))
        return nullptr;
    std::wstring path = std::wstring(tempDir) + L"ICTCKey.manifest";
    HANDLE f =
        CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (f == INVALID_HANDLE_VALUE)
        return nullptr;
    DWORD written = 0;
    WriteFile(f, kAppManifestXml, (DWORD)strlen(kAppManifestXml), &written, nullptr);
    CloseHandle(f);
    ACTCTXW act{};
    act.cbSize = sizeof(act);
    act.lpSource = path.c_str();
    act.lpApplicationName = L"ICTCKey";
    HANDLE ctx = CreateActCtxW(&act);
    if (ctx == INVALID_HANDLE_VALUE)
        return nullptr;
    ULONG_PTR cookie = 0;
    if (!ActivateActCtx(ctx, &cookie)) {
        ReleaseActCtx(ctx);
        return nullptr;
    }
    return ctx;
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR cmdLine, int) {
    // System-DPI-aware: nếu không, Windows bitmap-stretch toàn bộ cửa sổ trên
    // màn hình >96 DPI → chữ mờ, trông như ảnh phóng to. UI tự scale theo GetDpiForSystem.
    typedef BOOL(WINAPI * SetDpiCtx)(HANDLE);
    if (auto fn = (SetDpiCtx)GetProcAddress(GetModuleHandleW(L"user32.dll"), "SetProcessDpiAwarenessContext"))
        fn((HANDLE)(LONG_PTR)-2); // DPI_AWARENESS_CONTEXT_SYSTEM_AWARE
    else
        SetProcessDPIAware();

    HANDLE actCtx = ActivateAppManifest();
    // Mutex single-instance.
    HANDLE mutex = CreateMutexW(nullptr, TRUE, L"ICTCKeySingleInstance");
    if (GetLastError() == ERROR_ALREADY_EXISTS) {
        if (mutex)
            CloseHandle(mutex);
        return 0;
    }

    bool checkUi = wcsstr(cmdLine, L"--check-ui") != nullptr;
    bool startTray = wcsstr(cmdLine, L"--tray") != nullptr;

    AppContext ctx;
    ctx.exePath = ExePath();
    ctx.settings.Load();
    GetWorkspace(); // nạp workspace sớm

    InputHook hook(ctx.settings);
    ctx.hook = checkUi ? nullptr : &hook;
    ctx.engineRunning = false;

    auto saveAndReload = [&]() {
        ctx.settings.Save();
        hook.Reload();
        SetProofreaderUserWords(ctx.settings.UserWords);
    };
    ctx.OnSettingsSaved = saveAndReload;
    SetProofreaderUserWords(ctx.settings.UserWords);
    ctx.OnEngineToggled = [&]() {
        if (ctx.engineRunning) {
            hook.Stop();
            ctx.engineRunning = false;
        } else {
            if (hook.Start())
                ctx.engineRunning = true;
        }
        ctx.settings.EngineOn = ctx.engineRunning;
        ctx.settings.Save();
        UpdateTray(ctx);
        if (ctx.mainWindow)
            PostMessageW(ctx.mainWindow, WM_APP + 1, 0, 0);
    };

    if (!checkUi && ctx.settings.EngineOn) {
        if (hook.Start())
            ctx.engineRunning = true;
    }

    hook.OnConvert = [&]() {
        // Hook chạy trên UI thread của app (LL hook trong cùng message loop) nhưng
        // vẫn post message để tách khỏi callback hook.
        if (ctx.mainWindow)
            PostMessageW(ctx.mainWindow, WM_APP + 2, 0, 0);
        else {
            bool ok = ConvertClipboardText(ctx.settings, ctx.settings.ConvertMode);
            TrayBalloon(L"ICTC Key",
                        ok ? L"Đã chuyển mã nội dung clipboard." : L"Clipboard không có văn bản.");
        }
    };
    hook.OnModeChanged = [&](bool) {
        if (ctx.mainWindow)
            PostMessageW(ctx.mainWindow, WM_APP + 1, 0, 0);
        else
            UpdateTray(ctx);
    };

    CreateTray(ctx);
    ShowSettingsWindow(ctx);
    if (startTray || ctx.settings.StartMinimized) {
        if (ctx.mainWindow)
            ShowWindow(ctx.mainWindow, SW_HIDE);
    }

    MSG msg;
    while (GetMessageW(&msg, nullptr, 0, 0) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }

    hook.Stop();
    DestroyTray();
    ctx.settings.Save();
    if (mutex)
        CloseHandle(mutex);
    if (actCtx)
        ReleaseActCtx(actCtx);
    return 0;
}
