#include "ui_internal.h"

#include <windows.h>
#include <commdlg.h>
#include <shlobj.h>
#include <cstdio>

namespace ictckey {

static std::wstring GetEditText(HWND h) {
    int n = GetWindowTextLengthW(h);
    if (n <= 0)
        return L"";
    std::wstring s((size_t)n + 1, L'\0');
    GetWindowTextW(h, s.data(), n + 1);
    s.resize(n);
    return s;
}

// ---------- Hệ thống ----------

HWND BuildSystemPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_SYSTEM * 1000;
    const int ID_THEME = 1, ID_STARTUP = 2, ID_MINIMIZED = 3, ID_TRAY = 4, ID_OPEN = 5;

    int y = 16;
    MkHeader(ui, page, L"Giao diện", 16, y, 400);
    y += 28;
    HWND theme = MkCombo(ui, page, 16, y, 220, 200, base + ID_THEME);
    SendMessageW(theme, CB_ADDSTRING, 0, (LPARAM)L"Theo Windows");
    SendMessageW(theme, CB_ADDSTRING, 0, (LPARAM)L"Sáng");
    SendMessageW(theme, CB_ADDSTRING, 0, (LPARAM)L"Tối");
    SendMessageW(theme, CB_SETCURSEL, s.ThemeMode, 0);
    ui.On(base + ID_THEME, [&, theme]() {
        int sel = (int)SendMessageW(theme, CB_GETCURSEL, 0, 0);
        s.ThemeMode = sel >= 0 ? sel : 0;
        ui.Save();
        ApplyTheme(ui);
    });
    y += 44;

    MkHeader(ui, page, L"Khởi động", 16, y, 400);
    y += 28;
    bool startup = false;
    try {
        startup = GetRunAtStartup();
    } catch (...) {
    }
    HWND twStartup = MkToggleRow(ui, page, L"Khởi động cùng Windows", L"Tự khởi động khi đăng nhập.", 16, y,
                                 500, 54, base + ID_STARTUP, startup);
    ui.On(base + ID_STARTUP, [&, twStartup]() {
        bool v = ToggleRowValue(twStartup);
        SetRunAtStartup(v, ui.ctx.exePath);
    });
    y += 60;
    HWND twMin = MkToggleRow(ui, page, L"Mở thu nhỏ ở khay hệ thống", L"Khi khởi động, không hiện cửa sổ.",
                             16, y, 500, 54, base + ID_MINIMIZED, s.StartMinimized);
    ui.On(base + ID_MINIMIZED, [&, twMin]() {
        s.StartMinimized = ToggleRowValue(twMin);
        ui.Save();
    });
    y += 60;
    HWND twTray = MkToggleRow(ui, page, L"Đóng cửa sổ thì thu xuống khay", L"Nút X không thoát ứng dụng.", 16,
                              y, 500, 54, base + ID_TRAY, s.CloseToTray);
    ui.On(base + ID_TRAY, [&, twTray]() {
        s.CloseToTray = ToggleRowValue(twTray);
        ui.Save();
    });
    y += 68;

    MkHeader(ui, page, L"Dữ liệu", 16, y, 400);
    y += 28;
    MkButton(ui, page, L"Mở thư mục dữ liệu", 16, y, 200, 30, base + ID_OPEN);
    ui.On(base + ID_OPEN, [&]() {
        std::wstring dir = InputSettings::FilePath();
        size_t slash = dir.find_last_of(L"\\/");
        ShellExecuteW(ui.window, L"open", dir.substr(0, slash).c_str(), nullptr, nullptr, SW_SHOWNORMAL);
    });
    return page;
}

// ---------- Thông tin ----------

HWND BuildAboutPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_ABOUT * 1000;
    const int ID_EXPORT = 1, ID_IMPORT = 2, ID_RESET = 3;

    int y = 16;
    MkHeader(ui, page, L"ICTC Key 1.1 (C++)", 16, y, 400,
             L"Bộ gõ tiếng Việt kiểu EVKey/UniKey viết bằng C++/Win32.");
    y += 56;
    MkHint(ui, page,
           L"Telex/VNI tùy biến phím, gõ tắt giữ hoa-thường, ký hiệu nhanh, rà soát sửa lỗi đảo phím, lịch "
           L"sử chuyển mã.",
           16, y, 504);
    y += 44;
    MkHeader(ui, page, L"Cài đặt", 16, y, 400);
    y += 28;
    MkButton(ui, page, L"Xuất cài đặt...", 16, y, 160, 30, base + ID_EXPORT);
    MkButton(ui, page, L"Nhập cài đặt...", 186, y, 160, 30, base + ID_IMPORT);
    MkButton(ui, page, L"Đặt lại mặc định", 356, y, 160, 30, base + ID_RESET);
    y += 44;

    ui.On(base + ID_EXPORT, [&]() {
        wchar_t path[MAX_PATH] = L"ictckey-settings.json";
        OPENFILENAMEW ofn{};
        ofn.lStructSize = sizeof(ofn);
        ofn.hwndOwner = ui.window;
        ofn.lpstrFile = path;
        ofn.nMaxFile = MAX_PATH;
        ofn.lpstrFilter = L"JSON (*.json)\0*.json\0";
        ofn.lpstrDefExt = L"json";
        ofn.Flags = OFN_OVERWRITEPROMPT;
        if (!GetSaveFileNameW(&ofn))
            return;
        // Tái dùng ghi file settings
        std::wstring jsonPath = InputSettings::FilePath();
        // Copy file
        CopyFileW(jsonPath.c_str(), path, FALSE);
    });
    ui.On(base + ID_IMPORT, [&]() {
        wchar_t path[MAX_PATH] = L"";
        OPENFILENAMEW ofn{};
        ofn.lStructSize = sizeof(ofn);
        ofn.hwndOwner = ui.window;
        ofn.lpstrFile = path;
        ofn.nMaxFile = MAX_PATH;
        ofn.lpstrFilter = L"JSON (*.json)\0*.json\0Tất cả\0*.*\0";
        ofn.Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST;
        if (!GetOpenFileNameW(&ofn))
            return;
        CopyFileW(path, InputSettings::FilePath().c_str(), FALSE);
        s.Load();
        ui.Save();
        MessageBoxW(ui.window, L"Đã nhập cài đặt. Khởi động lại ứng dụng để áp dụng đầy đủ.", L"ICTC Key",
                    MB_ICONINFORMATION);
    });
    ui.On(base + ID_RESET, [&]() {
        if (MessageBoxW(ui.window, L"Đặt lại toàn bộ cài đặt về mặc định?", L"ICTC Key",
                        MB_YESNO | MB_ICONQUESTION) == IDYES) {
            s = InputSettings();
            ui.Save();
            MessageBoxW(ui.window, L"Đã đặt lại.", L"ICTC Key", MB_ICONINFORMATION);
        }
    });
    (void)GetEditText;
    return page;
}

} // namespace ictckey
