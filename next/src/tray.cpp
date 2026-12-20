#include "ui.h"
#include "ui_internal.h"
#include "convert.h"

#include <windows.h>
#include <shellapi.h>
#include <cstdio>
#include <vector>

namespace ictckey {

// ---------- Icon ----------

// Pixel nằm trong hình chữ nhật bo góc (bo tròn bán kính r)?
static bool InRoundRect(int x, int y, int s, int r) {
    int qx = x < r ? r - 1 - x : (x >= s - r ? x - (s - r - 1) : 0);
    int qy = y < r ? r - 1 - y : (y >= s - r ? y - (s - r - 1) : 0);
    return qx * qx + qy * qy <= r * r;
}

static HICON MakeLetterIcon(COLORREF bg, const wchar_t* letter) {
    const int S = 32, R = 7;
    HDC screen = GetDC(nullptr);
    HDC mem = CreateCompatibleDC(screen);
    HBITMAP bmp = CreateCompatibleBitmap(screen, S, S);
    HBITMAP old = (HBITMAP)SelectObject(mem, bmp);
    HBRUSH brush = CreateSolidBrush(bg);
    RECT rc{0, 0, S, S};
    FillRect(mem, &rc, brush);
    DeleteObject(brush);
    SetBkMode(mem, TRANSPARENT);
    SetTextColor(mem, RGB(255, 255, 255));
    HFONT font = CreateFontW(-20, 0, 0, 0, FW_BOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                             CLIP_DEFAULT_PRECIS, ANTIALIASED_QUALITY, DEFAULT_PITCH | FF_SWISS, L"Segoe UI");
    HFONT oldF = (HFONT)SelectObject(mem, font);
    DrawTextW(mem, letter, -1, &rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    SelectObject(mem, oldF);
    DeleteObject(font);
    SelectObject(mem, old);

    BITMAP bm{};
    GetObjectW(bmp, sizeof(bm), &bm);
    BITMAPINFOHEADER bih{};
    bih.biSize = sizeof(bih);
    bih.biWidth = bm.bmWidth;
    bih.biHeight = -bm.bmHeight; // top-down
    bih.biPlanes = 1;
    bih.biBitCount = 32;
    bih.biCompression = BI_RGB;
    std::vector<BYTE> bits(bm.bmWidth * bm.bmHeight * 4);
    GetDIBits(mem, bmp, 0, bm.bmHeight, bits.data(), (BITMAPINFO*)&bih, DIB_RGB_COLORS);
    // Mask 1bpp: bit=1 → trong suốt. Bo góc theo InRoundRect.
    int mw = (bm.bmWidth + 31) / 32 * 4;
    std::vector<BYTE> mask(mw * bm.bmHeight, 0);
    for (int y = 0; y < bm.bmHeight; y++)
        for (int x = 0; x < bm.bmWidth; x++)
            if (!InRoundRect(x, y, bm.bmWidth, R)) {
                int row = bm.bmHeight - 1 - y; // mask bottom-up
                mask[row * mw + x / 8] |= (BYTE)(0x80 >> (x % 8));
            }

    ICONINFO ii{};
    ii.fIcon = TRUE;
    ii.xHotspot = 0;
    ii.yHotspot = 0;
    ii.hbmColor = bmp;
    ii.hbmMask = CreateBitmap(bm.bmWidth, bm.bmHeight, 1, 1, mask.data());
    HICON icon = CreateIconIndirect(&ii);
    DeleteObject(ii.hbmMask);
    DeleteObject(bmp);
    DeleteDC(mem);
    ReleaseDC(nullptr, screen);
    return icon;
}

HICON StateIcon(int state) {
    switch (state) {
    case 2: return MakeLetterIcon(RGB(22, 163, 74), L"V");    // Việt - xanh
    case 1: return MakeLetterIcon(RGB(217, 119, 6), L"E");    // Anh - vàng
    default: return MakeLetterIcon(RGB(120, 130, 145), L"V"); // tắt - xám
    }
}

HICON AppIcon() {
    // Icon thật từ resource (app.rc), fallback icon chữ cái.
    HICON ic = (HICON)LoadImageW(GetModuleHandleW(nullptr), MAKEINTRESOURCEW(1), IMAGE_ICON, 32, 32,
                                 LR_DEFAULTCOLOR);
    if (ic)
        return ic;
    return MakeLetterIcon(RGB(37, 99, 235), L"V");
}

// ---------- Tray ----------

namespace {
AppContext* g_ctx = nullptr;
HWND g_trayWnd = nullptr;
NOTIFYICONDATAW g_nid{};
UINT g_trayMsg = 0;
HMENU g_menu = nullptr;
HICON g_icons[3] = {};

constexpr int IDM_OPEN = 1001, IDM_VIET = 1002, IDM_EN = 1003, IDM_POWER = 1004, IDM_EXIT = 1005;

LRESULT CALLBACK TrayWndProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l) {
    if (msg == g_trayMsg) {
        if (LOWORD(l) == WM_RBUTTONUP || LOWORD(l) == WM_CONTEXTMENU) {
            POINT pt;
            GetCursorPos(&pt);
            // Cập nhật checkmarks
            bool running = g_ctx && g_ctx->engineRunning;
            bool viet = g_ctx && g_ctx->hook && g_ctx->hook->Vietnamese();
            EnableMenuItem(g_menu, IDM_VIET, running ? MF_ENABLED : MF_GRAYED);
            EnableMenuItem(g_menu, IDM_EN, running ? MF_ENABLED : MF_GRAYED);
            CheckMenuItem(g_menu, IDM_VIET, MF_BYCOMMAND | (running && viet ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(g_menu, IDM_EN, MF_BYCOMMAND | (running && !viet ? MF_CHECKED : MF_UNCHECKED));
            MENUITEMINFOW mii{};
            mii.cbSize = sizeof(mii);
            mii.fMask = MIIM_STRING;
            mii.dwTypeData = (LPWSTR)(running ? L"Tắt bộ gõ" : L"Bật bộ gõ");
            SetMenuItemInfoW(g_menu, IDM_POWER, FALSE, &mii);
            SetForegroundWindow(hwnd);
            TrackPopupMenu(g_menu, TPM_RIGHTBUTTON, pt.x, pt.y, 0, hwnd, nullptr);
            PostMessageW(hwnd, WM_NULL, 0, 0);
        } else if (LOWORD(l) == WM_LBUTTONUP) {
            if (g_ctx && g_ctx->engineRunning && g_ctx->hook)
                g_ctx->hook->Toggle();
        } else if (LOWORD(l) == WM_LBUTTONDBLCLK) {
            ShowSettingsWindow(*g_ctx);
        }
        return 0;
    }
    if (msg == WM_COMMAND) {
        switch (LOWORD(w)) {
        case IDM_OPEN: ShowSettingsWindow(*g_ctx); break;
        case IDM_VIET:
            if (g_ctx && g_ctx->hook)
                g_ctx->hook->SetVietnamese(true);
            break;
        case IDM_EN:
            if (g_ctx && g_ctx->hook)
                g_ctx->hook->SetVietnamese(false);
            break;
        case IDM_POWER:
            if (g_ctx && g_ctx->OnEngineToggled)
                g_ctx->OnEngineToggled();
            break;
        case IDM_EXIT:
            if (g_ctx && g_ctx->hook)
                g_ctx->hook->Stop();
            PostQuitMessage(0);
            break;
        }
        return 0;
    }
    if (msg == RegisterWindowMessageW(L"TaskbarCreated")) {
        // Explorer khởi động lại → thêm lại icon.
        Shell_NotifyIconW(NIM_DELETE, &g_nid);
        g_nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
        Shell_NotifyIconW(NIM_ADD, &g_nid);
        return 0;
    }
    return DefWindowProcW(hwnd, msg, w, l);
}
} // namespace

void CreateTray(AppContext& ctx) {
    g_ctx = &ctx;
    g_trayMsg = RegisterWindowMessageW(L"ICTCKeyTray");
    for (int i = 0; i < 3; i++)
        g_icons[i] = StateIcon(i);

    g_menu = CreatePopupMenu();
    AppendMenuW(g_menu, MF_STRING, IDM_OPEN, L"Mở ICTC Key");
    AppendMenuW(g_menu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(g_menu, MF_STRING, IDM_VIET, L"Tiếng Việt");
    AppendMenuW(g_menu, MF_STRING, IDM_EN, L"Tiếng Anh");
    AppendMenuW(g_menu, MF_STRING, IDM_POWER, L"Bật bộ gõ");
    AppendMenuW(g_menu, MF_SEPARATOR, 0, nullptr);
    AppendMenuW(g_menu, MF_STRING, IDM_EXIT, L"Thoát");

    WNDCLASSW wc{};
    wc.lpfnWndProc = TrayWndProc;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpszClassName = L"ICTCKeyTrayWnd";
    RegisterClassW(&wc);
    g_trayWnd = CreateWindowExW(0, wc.lpszClassName, L"ICTCKeyTray", 0, 0, 0, 0, 0, HWND_MESSAGE, nullptr,
                                wc.hInstance, nullptr);

    g_nid.cbSize = sizeof(g_nid);
    g_nid.hWnd = g_trayWnd;
    g_nid.uID = 1;
    g_nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
    g_nid.uCallbackMessage = g_trayMsg;
    g_nid.hIcon = g_icons[2];
    wcscpy_s(g_nid.szTip, L"ICTC Key · Tiếng Việt");
    Shell_NotifyIconW(NIM_ADD, &g_nid);
    UpdateTray(ctx);
}

void DestroyTray() {
    Shell_NotifyIconW(NIM_DELETE, &g_nid);
    if (g_menu)
        DestroyMenu(g_menu);
    for (int i = 0; i < 3; i++)
        if (g_icons[i])
            DestroyIcon(g_icons[i]);
    if (g_trayWnd)
        DestroyWindow(g_trayWnd);
}

void UpdateTray(AppContext& ctx) {
    if (!g_trayWnd)
        return;
    bool running = ctx.engineRunning;
    bool viet = ctx.hook && ctx.hook->Vietnamese();
    int state = !running ? 0 : viet ? 2 : 1;
    g_nid.hIcon = g_icons[state];
    std::wstring tip = L"ICTC Key · " + std::wstring(!running ? L"đang tắt"
                                                     : viet   ? L"Tiếng Việt"
                                                              : L"Tiếng Anh");
    wcsncpy_s(g_nid.szTip, tip.c_str(), _TRUNCATE);
    g_nid.uFlags = NIF_ICON | NIF_TIP;
    Shell_NotifyIconW(NIM_MODIFY, &g_nid);
}

void RefreshTrayState(AppContext& ctx) {
    UpdateTray(ctx);
}

void TrayBalloon(const wchar_t* title, const wchar_t* text) {
    if (!g_trayWnd)
        return;
    NOTIFYICONDATAW nid = g_nid;
    nid.uFlags = NIF_INFO;
    wcsncpy_s(nid.szInfoTitle, title, _TRUNCATE);
    wcsncpy_s(nid.szInfo, text, _TRUNCATE);
    nid.dwInfoFlags = NIIF_INFO;
    nid.uTimeout = 2500;
    Shell_NotifyIconW(NIM_MODIFY, &nid);
}

// ---------- Clipboard convert ----------

bool ConvertClipboardText(const InputSettings& settings, int mode) {
    if (!IsClipboardFormatAvailable(CF_UNICODETEXT))
        return false;
    if (!OpenClipboard(nullptr))
        return false;
    HANDLE h = GetClipboardData(CF_UNICODETEXT);
    std::wstring text;
    if (h) {
        const wchar_t* p = (const wchar_t*)GlobalLock(h);
        if (p) {
            text = p;
            GlobalUnlock(h);
        }
    }
    CloseClipboard();
    if (text.empty())
        return false;
    std::wstring converted = TextConvert(text, mode);
    if (!OpenClipboard(nullptr))
        return false;
    EmptyClipboard();
    size_t bytes = (converted.size() + 1) * sizeof(wchar_t);
    HGLOBAL mem = GlobalAlloc(GMEM_MOVEABLE, bytes);
    if (mem) {
        void* p = GlobalLock(mem);
        memcpy(p, converted.c_str(), bytes);
        GlobalUnlock(mem);
        SetClipboardData(CF_UNICODETEXT, mem);
    }
    CloseClipboard();
    return true;
}

} // namespace ictckey
