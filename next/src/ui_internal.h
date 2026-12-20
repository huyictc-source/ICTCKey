#pragma once
#include "ui.h"
#include "workspace.h"

#include <map>
#include <functional>
#include <vector>

namespace ictckey {

// ID trang
constexpr int PAGE_INPUT = 0, PAGE_KEYS = 1, PAGE_MACRO = 2, PAGE_APPS = 3, PAGE_CONVERT = 4,
              PAGE_SNIPPETS = 5, PAGE_REVIEW = 6, PAGE_SYSTEM = 7, PAGE_ABOUT = 8, PAGE_SYMBOLS = 9;
constexpr int PAGE_COUNT = 10;

struct PageDef {
    const wchar_t* Title;
    const wchar_t* Icon;
};
extern const PageDef PageDefs[PAGE_COUNT];

struct Ui {
    AppContext& ctx;
    HWND window = nullptr;
    HWND navPanel = nullptr;
    HWND content = nullptr;
    HWND statusBar = nullptr;
    int currentPage = -1;
    HFONT font = nullptr, fontBold = nullptr, fontSmall = nullptr, fontTitle = nullptr;
    HBRUSH brushBg = nullptr, brushNav = nullptr, brushContent = nullptr, brushEdit = nullptr,
           brushBtn = nullptr, brushHeader = nullptr, brushAccent = nullptr;
    bool dark = false;
    // Màu theme (RGB) — ApplyTheme cập nhật.
    COLORREF cAccent = 0, cAccentSoft = 0, cSidebar = 0, cSidebarHover = 0, cSidebarSel = 0, cText = 0,
             cTextDim = 0, cContent = 0, cStatus = 0, cBorder = 0, cSuccess = 0, cWarn = 0, cOff = 0;
    // Handler cho WM_COMMAND: id → callback
    std::map<int, std::function<void()>> commands;
    // Cửa sổ các trang (PAGE_* → HWND)
    std::map<int, HWND> pages;
    // Lưu cài đặt + áp dụng vào hook.
    void Save();
    // Hiện trang theo chỉ số.
    void ShowPage(int id);
    // Đăng ký handler cho control id.
    void On(int id, std::function<void()> fn) { commands[id] = std::move(fn); }
};

// Tạo cửa sổ trang con (class ICTCKeyPage, parent = ui.content).
HWND MkPage(Ui& ui);

// Tạo control chuẩn.
HWND MkControl(HWND parent, const wchar_t* cls, const wchar_t* text, DWORD style, int x, int y, int w, int h,
               int id, Ui& ui);
HWND MkLabel(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h);
// Tiêu đề nhóm trong trang: chữ đậm cỡ lớn + mô tả nhỏ bên dưới (tuỳ chọn).
HWND MkHeader(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, const wchar_t* desc = nullptr);
// Nhãn mô tả nhỏ màu mờ.
HWND MkHint(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h = 18);
HWND MkButton(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h, int id,
              bool primary = false);
HWND MkCheck(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h, int id, bool checked);
// Toggle row giống C# SettingRow: label + mô tả nhỏ trái, toggle pill phải.
// Trả HWND; đọc state: g_toggleRows, g_toggleState. height thường = 54.
HWND MkToggleRow(Ui& ui, HWND parent, const wchar_t* label, const wchar_t* desc, int x, int y, int w, int h,
                 int id, bool on);
bool ToggleRowValue(HWND btn);
HWND MkEdit(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h, int id,
            bool multiline = false, bool readOnly = false);
HWND MkCombo(Ui& ui, HWND parent, int x, int y, int w, int h, int id);
HWND MkList(Ui& ui, HWND parent, int x, int y, int w, int h, int id);

// Các trang — mỗi hàm tạo HWND con gắn vào content.
HWND BuildInputPage(Ui& ui);
HWND BuildKeysPage(Ui& ui);
HWND BuildMacroPage(Ui& ui);
HWND BuildAppsPage(Ui& ui);
HWND BuildConvertPage(Ui& ui);
HWND BuildSnippetsPage(Ui& ui);
HWND BuildReviewPage(Ui& ui);
HWND BuildSystemPage(Ui& ui);
HWND BuildAboutPage(Ui& ui);
HWND BuildSymbolsPage(Ui& ui);

// Theme
void ApplyTheme(Ui& ui);
void SetControlFont(HWND hwnd, HFONT font);

// VK ↔ tên phím cho trang Phím tắt.
std::wstring VkName(int vk);
int VkFromName(const std::wstring& name);
extern const wchar_t* const VkNames[];
extern const int VkValues[];
extern const int VkCount;

// Workspace (mẫu văn bản + liên kết ICTC) — xem workspace.h

// Proofreader
struct Suggestion {
    int start;
    std::wstring original, replacement, group, reason;
};
std::vector<Suggestion> ReviewText(const std::wstring& text);
// Từ điển cá nhân: nạp từ settings.UserWords (gọi khi settings đổi).
void SetProofreaderUserWords(const std::vector<std::wstring>& words);

} // namespace ictckey
