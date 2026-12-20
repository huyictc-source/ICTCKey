#include "ui_internal.h"
#include "convert.h"
#include "normalize.h"

#include <windows.h>
#include <windowsx.h>
#include <commctrl.h>
#include <shellapi.h>
#include <dwmapi.h>
#include <cmath>
#include <cstdio>
#include <set>

namespace ictckey {

const PageDef PageDefs[PAGE_COUNT] = {{L"Gõ phím", L"keyboard"},  {L"Phím tắt", L"shortcut"},
                                      {L"Gõ tắt", L"abbrev"},     {L"Ứng dụng", L"apps"},
                                      {L"Chuyển mã", L"convert"}, {L"Mẫu văn bản", L"snippet"},
                                      {L"Rà soát", L"review"},    {L"Hệ thống", L"system"},
                                      {L"Thông tin", L"about"},   {L"Ký hiệu", L"symbol"}};

// ---------- Bảng phím tắt ----------
const wchar_t* const VkNames[] = {
    L"Không phím", L"A",  L"B",   L"C",   L"D",   L"E",     L"F",   L"G",    L"H",  L"I",  L"J",
    L"K",          L"L",  L"M",   L"N",   L"O",   L"P",     L"Q",   L"R",    L"S",  L"T",  L"U",
    L"V",          L"W",  L"X",   L"Y",   L"Z",   L"0",     L"1",   L"2",    L"3",  L"4",  L"5",
    L"6",          L"7",  L"8",   L"9",   L"F1",  L"F2",    L"F3",  L"F4",   L"F5", L"F6", L"F7",
    L"F8",         L"F9", L"F10", L"F11", L"F12", L"Space", L"Tab", L"Enter"};
const int VkValues[] = {0,     'A',   'B',    'C',    'D',    'E',      'F',    'G',      'H',   'I',   'J',
                        'K',   'L',   'M',    'N',    'O',    'P',      'Q',    'R',      'S',   'T',   'U',
                        'V',   'W',   'X',    'Y',    'Z',    '0',      '1',    '2',      '3',   '4',   '5',
                        '6',   '7',   '8',    '9',    VK_F1,  VK_F2,    VK_F3,  VK_F4,    VK_F5, VK_F6, VK_F7,
                        VK_F8, VK_F9, VK_F10, VK_F11, VK_F12, VK_SPACE, VK_TAB, VK_RETURN};
const int VkCount = sizeof(VkValues) / sizeof(VkValues[0]);

std::wstring VkName(int vk) {
    for (int i = 0; i < VkCount; i++)
        if (VkValues[i] == vk)
            return VkNames[i];
    wchar_t buf[32];
    swprintf(buf, 32, L"VK 0x%02X", vk);
    return buf;
}
int VkFromName(const std::wstring& name) {
    for (int i = 0; i < VkCount; i++)
        if (name == VkNames[i])
            return VkValues[i];
    return 0;
}

// ---------- Trạng thái UI toàn cục ----------
namespace {
Ui* g_ui = nullptr;
std::map<int, HWND> g_navButtons;
static float g_dpiScale = 1.0f; // DPI/96 — set 1 lần khi tạo UI
static int SX(int v) {
    return (int)(v * g_dpiScale + 0.5f);
}
std::set<HWND> g_dimLabels;          // STATIC hiển thị màu mờ
static std::set<HWND> g_ownBtns;     // nút pushbutton owner-draw trong trang
static std::set<HWND> g_primaryBtns; // nút primary (nền accent)
static std::set<HWND> g_accentBars;  // gạch accent đầu tiêu đề nhóm
HWND g_hotItem = nullptr;            // owner-draw button đang hover
WNDPROC g_btnProc = nullptr;         // proc gốc của class BUTTON (để subclass)

static std::set<HWND> g_toggleRows; // ToggleRow owner-draw windows
static std::map<HWND, bool> g_toggleState;
static std::map<HWND, std::wstring> g_toggleLabel;
static std::map<HWND, std::wstring> g_toggleDesc;

// Forward declaration toàn cục — định nghĩa nằm sau MkToggleRow (xem cuối anonymous namespace).

constexpr int ID_MODE_PILL = 90001, ID_POWER_BTN = 90002;
constexpr int NAV_BASE = 10000;
constexpr int ID_NAVPANEL = 89998, ID_CONTENT = 89997, ID_STATUSBAR = 89996;
} // namespace

// Forward declaration toàn cục — định nghĩa thật nằm sau MkToggleRow.
LRESULT CALLBACK OdsButtonProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l);

// ---------- Ui ----------

void Ui::Save() {
    ctx.settings.Save();
    if (ctx.OnSettingsSaved)
        ctx.OnSettingsSaved();
}

void Ui::ShowPage(int id) {
    if (id < 0 || id >= PAGE_COUNT || id == currentPage)
        return;
    currentPage = id;
    HWND child = GetWindow(content, GW_CHILD);
    while (child) {
        HWND next = GetWindow(child, GW_HWNDNEXT);
        ShowWindow(child, SW_HIDE);
        child = next;
    }
    auto it = pages.find(id);
    if (it != pages.end())
        ShowWindow(it->second, SW_SHOW);
    InvalidateRect(window, nullptr, TRUE);
}

// ---------- Control factories ----------

HWND MkPage(Ui& ui) {
    return CreateWindowExW(0, L"ICTCKeyPage", L"", WS_CHILD | WS_CLIPCHILDREN | WS_CLIPSIBLINGS | WS_VSCROLL,
                           0, 0, 10, 10, ui.content, nullptr, GetModuleHandleW(nullptr), nullptr);
}

static void SetFontAll(HWND hwnd, HFONT font) {
    SendMessageW(hwnd, WM_SETFONT, (WPARAM)font, TRUE);
}

void SetControlFont(HWND hwnd, HFONT font) {
    SetFontAll(hwnd, font);
}

HWND MkControl(HWND parent, const wchar_t* cls, const wchar_t* text, DWORD style, int x, int y, int w, int h,
               int id, Ui& ui) {
    HWND c = CreateWindowExW(0, cls, text, style | WS_CHILD | WS_VISIBLE, SX(x), SX(y), SX(w), SX(h), parent,
                             (HMENU)(INT_PTR)id, GetModuleHandleW(nullptr), nullptr);
    if (c)
        SetFontAll(c, ui.font);
    return c;
}

HWND MkLabel(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h) {
    return MkControl(parent, L"STATIC", text, SS_LEFT, x, y, w, h, 0, ui);
}

// Nhãn mô tả nhỏ, màu mờ.
HWND MkHint(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h) {
    HWND c = MkControl(parent, L"STATIC", text, SS_LEFT, x, y, w, h, 0, ui);
    SendMessageW(c, WM_SETFONT, (WPARAM)ui.fontSmall, TRUE);
    g_dimLabels.insert(c);
    return c;
}

// Tiêu đề nhóm: chữ đậm + mô tả nhỏ màu mờ (tuỳ chọn).
HWND MkHeader(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, const wchar_t* desc) {
    // Gạch accent 4px trước tiêu đề — phân cấp nhóm rõ ràng.
    HWND bar = MkControl(parent, L"STATIC", L"", SS_LEFT, x, y + 4, 4, 18, 0, ui);
    g_accentBars.insert(bar);
    HWND t = MkControl(parent, L"STATIC", text, SS_LEFT, x + 12, y, w - 12, 26, 0, ui);
    SendMessageW(t, WM_SETFONT, (WPARAM)ui.fontBold, TRUE);
    if (desc)
        MkHint(ui, parent, desc, x + 12, y + 28, w - 12);
    return t;
}

static void SubclassOds(HWND btn);

HWND MkButton(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h, int id, bool primary) {
    DWORD style = BS_PUSHBUTTON | BS_OWNERDRAW;
    if (primary)
        style |= BS_DEFPUSHBUTTON;
    HWND c = MkControl(parent, L"BUTTON", text, style, x, y, w, h, id, ui);
    if (c) {
        g_ownBtns.insert(c);
        if (primary)
            g_primaryBtns.insert(c);
        SubclassOds(c);
    }
    return c;
}

HWND MkCheck(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h, int id, bool checked) {
    HWND c = MkControl(parent, L"BUTTON", text, BS_AUTOCHECKBOX, x, y, w, h, id, ui);
    if (c && checked)
        SendMessageW(c, BM_SETCHECK, BST_CHECKED, 0);
    return c;
}

HWND MkToggleRow(Ui& ui, HWND parent, const wchar_t* label, const wchar_t* desc, int x, int y, int w, int h,
                 int id, bool on) {
    HWND btn = MkControl(parent, L"BUTTON", L"", BS_OWNERDRAW | BS_NOTIFY, x, y, w, h, id, ui);
    if (!btn)
        return nullptr;
    g_toggleRows.insert(btn);
    g_toggleState[btn] = on;
    g_toggleLabel[btn] = label ? label : L"";
    g_toggleDesc[btn] = desc ? desc : L"";
    // Subclass for hover
    if (!g_btnProc)
        g_btnProc = (WNDPROC)GetClassLongPtrW(btn, GCLP_WNDPROC);
    SetWindowLongPtrW(btn, GWLP_WNDPROC, reinterpret_cast<LONG_PTR>(&OdsButtonProc));
    return btn;
}

bool ToggleRowValue(HWND btn) {
    return g_toggleState.count(btn) ? g_toggleState[btn] : false;
}

HWND MkEdit(Ui& ui, HWND parent, const wchar_t* text, int x, int y, int w, int h, int id, bool multiline,
            bool readOnly) {
    DWORD style = ES_AUTOHSCROLL;
    if (multiline)
        style = ES_MULTILINE | ES_AUTOVSCROLL | WS_VSCROLL | ES_WANTRETURN;
    if (readOnly)
        style |= ES_READONLY;
    return MkControl(parent, L"EDIT", text, style, x, y, w, h, id, ui);
}

HWND MkCombo(Ui& ui, HWND parent, int x, int y, int w, int h, int id) {
    HWND c = MkControl(parent, L"COMBOBOX", L"", CBS_DROPDOWNLIST | WS_VSCROLL, x, y, w, h, id, ui);
    if (c)
        SendMessageW(c, CB_SETITEMHEIGHT, -1, SX(22)); // item cao vừa font, không bị cắt dấu
    return c;
}

HWND MkList(Ui& ui, HWND parent, int x, int y, int w, int h, int id) {
    return MkControl(parent, L"LISTBOX", L"", LBS_NOTIFY | WS_VSCROLL | LBS_EXTENDEDSEL, x, y, w, h, id, ui);
}

// ---------- Vẽ GDI ----------

static void IconFrame(HDC dc, int x, int y, int w, int h, COLORREF c) {
    HPEN p = CreatePen(PS_SOLID, 1, c);
    HPEN o = (HPEN)SelectObject(dc, p);
    HBRUSH b = (HBRUSH)GetStockObject(NULL_BRUSH);
    HBRUSH ob = (HBRUSH)SelectObject(dc, b);
    Rectangle(dc, x, y, x + w, y + h);
    SelectObject(dc, o);
    SelectObject(dc, ob);
    DeleteObject(p);
}
static void IconFillRect(HDC dc, int x, int y, int w, int h, COLORREF c) {
    HBRUSH b = CreateSolidBrush(c);
    HBRUSH o = (HBRUSH)SelectObject(dc, b);
    RECT r{x, y, x + w, y + h};
    FillRect(dc, &r, b);
    SelectObject(dc, o);
    DeleteObject(b);
}
static void IconLine(HDC dc, int x1, int y1, int x2, int y2, COLORREF c, int w = 1) {
    HPEN p = CreatePen(PS_SOLID, w, c);
    HPEN o = (HPEN)SelectObject(dc, p);
    MoveToEx(dc, x1, y1, nullptr);
    LineTo(dc, x2, y2);
    SelectObject(dc, o);
    DeleteObject(p);
}
static void IconPoly(HDC dc, const POINT* pts, int n, COLORREF c, bool fill) {
    HPEN p = CreatePen(PS_SOLID, 1, c);
    HPEN op = (HPEN)SelectObject(dc, p);
    HBRUSH bf = fill ? CreateSolidBrush(c) : (HBRUSH)GetStockObject(NULL_BRUSH);
    HBRUSH ob = (HBRUSH)SelectObject(dc, bf);
    Polygon(dc, pts, n);
    SelectObject(dc, op);
    SelectObject(dc, ob);
    if (fill)
        DeleteObject(bf);
    DeleteObject(p);
}
static void IconCircle(HDC dc, int x, int y, int w, int h, COLORREF c, bool fill = false) {
    HBRUSH nb = (HBRUSH)GetStockObject(NULL_BRUSH);
    HBRUSH ob = (HBRUSH)SelectObject(dc, nb);
    HPEN p = CreatePen(PS_SOLID, 1, c);
    HPEN op = (HPEN)SelectObject(dc, p);
    Ellipse(dc, x, y, x + w, y + h);
    SelectObject(dc, op);
    SelectObject(dc, ob);
    DeleteObject(p);
    if (fill)
        IconFillRect(dc, x + w / 2 - 1, y + h / 2 - 1, 2, 2, c);
}

// Icon nav 22x22 tại (x,y).
void DrawNavIcon(HDC dc, int page, int x, int y, COLORREF c) {
    switch (page) {
    case 0: { // bàn phím
        IconFrame(dc, x + 1, y + 4, 20, 14, c);
        for (int r = 0; r < 2; r++)
            for (int k = 0; k < 4; k++)
                IconFrame(dc, x + 3 + k * 4, y + 6 + r * 5, 3, 3, c);
        IconLine(dc, x + 4, y + 17, x + 18, y + 17, c);
        break;
    }
    case 1: { // tia sét
        POINT pts[] = {{x + 13, y + 1}, {x + 6, y + 13}, {x + 10, y + 13},
                       {x + 9, y + 21}, {x + 17, y + 8}, {x + 12, y + 8}};
        IconPoly(dc, pts, 6, c, true);
        break;
    }
    case 2: { // bút chì
        IconLine(dc, x + 5, y + 17, x + 17, y + 5, c, 2);
        IconPoly(dc, (POINT[]){{x + 16, y + 2}, {x + 20, y + 6}, {x + 17, y + 5}}, 3, c, true);
        IconLine(dc, x + 4, y + 13, x + 8, y + 17, c);
        break;
    }
    case 3: { // lưới ứng dụng
        IconFrame(dc, x + 2, y + 2, 8, 8, c);
        IconFrame(dc, x + 12, y + 2, 8, 8, c);
        IconFrame(dc, x + 2, y + 12, 8, 8, c);
        IconFrame(dc, x + 12, y + 12, 8, 8, c);
        break;
    }
    case 4: { // hai mũi tên chuyển đổi
        IconLine(dc, x + 3, y + 7, x + 18, y + 7, c);
        IconPoly(dc, (POINT[]){{x + 3, y + 4}, {x + 8, y + 7}, {x + 3, y + 10}}, 3, c, true);
        IconLine(dc, x + 3, y + 15, x + 18, y + 15, c);
        IconPoly(dc, (POINT[]){{x + 18, y + 12}, {x + 13, y + 15}, {x + 18, y + 18}}, 3, c, true);
        break;
    }
    case 5: { // tài liệu
        IconFrame(dc, x + 5, y + 2, 12, 18, c);
        IconPoly(dc, (POINT[]){{x + 13, y + 2}, {x + 17, y + 6}, {x + 13, y + 6}}, 3, c, true);
        IconLine(dc, x + 8, y + 10, x + 14, y + 10, c);
        IconLine(dc, x + 8, y + 13, x + 14, y + 13, c);
        break;
    }
    case 6: { // vòng tròn + dấu tích
        IconCircle(dc, x + 3, y + 3, 16, 16, c);
        IconLine(dc, x + 7, y + 11, x + 10, y + 14, c, 2);
        IconLine(dc, x + 10, y + 14, x + 15, y + 8, c, 2);
        break;
    }
    case 7: { // bánh răng
        const double pi = 3.14159265358979;
        for (int i = 0; i < 8; i++) {
            double a = i * pi / 4;
            IconLine(dc, x + 11 + (int)(6 * cos(a)), y + 11 + (int)(6 * sin(a)), x + 11 + (int)(9 * cos(a)),
                     y + 11 + (int)(9 * sin(a)), c);
        }
        IconCircle(dc, x + 6, y + 6, 10, 10, c);
        IconFillRect(dc, x + 10, y + 10, 2, 2, c);
        break;
    }
    case 8: { // chữ i — thông tin
        IconCircle(dc, x + 4, y + 3, 14, 14, c);
        IconLine(dc, x + 11, y + 7, x + 11, y + 13, c, 2);
        IconFillRect(dc, x + 10, y + 15, 2, 2, c);
        break;
    }
    default: { // dấu # — ký hiệu
        IconLine(dc, x + 5, y + 3, x + 5, y + 19, c, 2);
        IconLine(dc, x + 15, y + 3, x + 15, y + 19, c, 2);
        IconLine(dc, x + 3, y + 8, x + 19, y + 8, c, 2);
        IconLine(dc, x + 3, y + 14, x + 19, y + 14, c, 2);
        break;
    }
    case 9: { // ký hiệu: dấu #
        IconLine(dc, x + 7, y + 3, x + 7, y + 19, c, 2);
        IconLine(dc, x + 15, y + 3, x + 15, y + 19, c, 2);
        IconLine(dc, x + 3, y + 8, x + 19, y + 8, c);
        IconLine(dc, x + 3, y + 14, x + 19, y + 14, c);
        break;
    }
    }
}

static void RoundFill(HDC dc, const RECT& rc, int rad, COLORREF color) {
    HBRUSH b = CreateSolidBrush(color);
    HRGN rgn = CreateRoundRectRgn(rc.left, rc.top, rc.right + 1, rc.bottom + 1, rad, rad);
    FillRgn(dc, rgn, b);
    DeleteObject(rgn);
    DeleteObject(b);
}
static void RoundFrame(HDC dc, const RECT& rc, int rad, COLORREF color, int penW = 1) {
    HPEN p = CreatePen(PS_SOLID, penW, color);
    HPEN op = (HPEN)SelectObject(dc, p);
    HBRUSH nb = (HBRUSH)GetStockObject(NULL_BRUSH);
    HBRUSH on = (HBRUSH)SelectObject(dc, nb);
    RoundRect(dc, rc.left, rc.top, rc.right, rc.bottom, rad, rad);
    SelectObject(dc, op);
    SelectObject(dc, on);
    DeleteObject(p);
}

// ---------- ToggleRow owner-draw ----------
// Row card: label trái + mô tả nhỏ + toggle pill phải, giống C# SettingRow.
static void DrawToggleRow(HDC dc, const RECT& rc, HWND btn, bool hot, Ui& ui) {
    bool on = g_toggleState.count(btn) ? g_toggleState[btn] : false;
    // Nền card
    COLORREF bg = ui.dark ? RGB(36, 38, 46) : RGB(255, 255, 255);
    COLORREF border = ui.dark ? RGB(60, 64, 76) : RGB(214, 218, 228);
    if (hot)
        bg = ui.dark ? RGB(44, 46, 56) : RGB(248, 250, 255);
    RECT card{rc.left + 1, rc.top + 2, rc.right - 1, rc.bottom - 2};
    HRGN rgn = CreateRoundRectRgn(card.left, card.top, card.right + 1, card.bottom + 1, SX(7), SX(7));
    HBRUSH bgBr = CreateSolidBrush(bg);
    FillRgn(dc, rgn, bgBr);
    DeleteObject(bgBr);
    // Border
    HPEN borderPen = CreatePen(PS_SOLID, 1, border);
    HGDIOBJ oldPen = SelectObject(dc, borderPen);
    HGDIOBJ oldBr = SelectObject(dc, GetStockObject(NULL_BRUSH));
    RoundRect(dc, card.left, card.top, card.right, card.bottom, SX(7), SX(7));
    SelectObject(dc, oldPen);
    SelectObject(dc, oldBr);
    DeleteObject(borderPen);
    // Text
    SetBkMode(dc, TRANSPARENT);
    auto& label = g_toggleLabel[btn];
    auto& desc = g_toggleDesc[btn];
    int tx = rc.left + SX(14);
    if (!desc.empty()) {
        RECT lr{tx, rc.top, rc.right - SX(60), rc.top + (rc.bottom - rc.top) / 2 + 2};
        HGDIOBJ of = SelectObject(dc, ui.fontBold);
        SetTextColor(dc, ui.cText);
        DrawTextW(dc, label.c_str(), -1, &lr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
        SelectObject(dc, of);
        RECT dr{tx, rc.top + (rc.bottom - rc.top) / 2 - 2, rc.right - SX(60), rc.bottom};
        HGDIOBJ of2 = SelectObject(dc, ui.fontSmall);
        SetTextColor(dc, ui.cTextDim);
        DrawTextW(dc, desc.c_str(), -1, &dr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
        SelectObject(dc, of2);
    } else {
        RECT lr{tx, rc.top, rc.right - SX(60), rc.bottom};
        HGDIOBJ of = SelectObject(dc, ui.font);
        SetTextColor(dc, ui.cText);
        DrawTextW(dc, label.c_str(), -1, &lr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
        SelectObject(dc, of);
    }
    // Toggle pill phải: 36x20 px
    int tw = SX(36), th = SX(20);
    int tx2 = rc.right - tw - SX(14);
    int ty = rc.top + (rc.bottom - rc.top - th) / 2;
    RECT pill{tx2, ty, tx2 + tw, ty + th};
    COLORREF track = on ? ui.cAccent : (ui.dark ? RGB(72, 76, 88) : RGB(190, 196, 206));
    HRGN pillRgn = CreateRoundRectRgn(pill.left, pill.top, pill.right + 1, pill.bottom + 1, th, th);
    HBRUSH pillBr = CreateSolidBrush(track);
    FillRgn(dc, pillRgn, pillBr);
    DeleteObject(pillBr);
    DeleteObject(pillRgn);
    // Knob
    int knobD = th - SX(4);
    int knobX = on ? pill.right - knobD - SX(2) : pill.left + SX(2);
    int knobY = ty + SX(2);
    HBRUSH whiteBr = CreateSolidBrush(RGB(255, 255, 255));
    SelectObject(dc, whiteBr);
    SelectObject(dc, GetStockObject(NULL_PEN));
    Ellipse(dc, knobX, knobY, knobX + knobD, knobY + knobD);
    DeleteObject(whiteBr);
    DeleteObject(rgn);
}

void DrawNavItem(HDC dc, const RECT& rc, int page, bool selected, bool hot, Ui& ui) {
    if (selected)
        RoundFill(dc, rc, SX(8), ui.cSidebarSel);
    else if (hot)
        RoundFill(dc, rc, SX(8), ui.cSidebarHover);
    // Pill indicator: vạch dọc 3px bên trái khi selected
    if (selected) {
        RECT pill{rc.left + SX(2), rc.top + SX(5), rc.left + SX(5), rc.bottom - SX(5)};
        HRGN rgn = CreateRoundRectRgn(pill.left, pill.top, pill.right + 1, pill.bottom + 1, SX(3), SX(3));
        HBRUSH acBr = CreateSolidBrush(ui.cAccent);
        FillRgn(dc, rgn, acBr);
        DeleteObject(acBr);
        DeleteObject(rgn);
    }
    COLORREF iconColor = selected ? ui.cAccent : ui.cTextDim;
    COLORREF textColor = selected ? ui.cAccent : ui.cText;
    int iy = rc.top + (rc.bottom - rc.top - 22) / 2;
    DrawNavIcon(dc, page, rc.left + 14, iy, iconColor);
    RECT tr{rc.left + 46, rc.top, rc.right - 10, rc.bottom};
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, textColor);
    HGDIOBJ of = SelectObject(dc, selected ? ui.fontBold : ui.font);
    DrawTextW(dc, PageDefs[page].Title, -1, &tr, DT_VCENTER | DT_SINGLELINE | DT_LEFT);
    SelectObject(dc, of);
}

void DrawModePill(HDC dc, const RECT& rc, Ui& ui) {
    bool running = ui.ctx.engineRunning;
    bool viet = ui.ctx.hook ? ui.ctx.hook->Vietnamese() : ui.ctx.settings.Vietnamese;
    COLORREF bg = !running ? ui.cOff : viet ? ui.cSuccess : ui.cWarn;
    RoundFill(dc, rc, (rc.bottom - rc.top) / 2, bg);
    int cy = rc.top + (rc.bottom - rc.top) / 2;
    int dot = SX(4);
    HBRUSH w = CreateSolidBrush(RGB(255, 255, 255));
    HGDIOBJ ob = SelectObject(dc, w);
    Ellipse(dc, rc.left + SX(12), cy - dot, rc.left + SX(20), cy + dot);
    SelectObject(dc, ob);
    DeleteObject(w);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, RGB(255, 255, 255));
    HGDIOBJ of = SelectObject(dc, ui.fontBold);
    RECT tr{rc.left + 30, rc.top, rc.right - 10, rc.bottom};
    const wchar_t* text = !running ? L"Đang tắt" : viet ? L"Tiếng Việt" : L"Tiếng Anh";
    DrawTextW(dc, text, -1, &tr, DT_VCENTER | DT_SINGLELINE | DT_LEFT);
    SelectObject(dc, of);
}

void DrawPowerBtn(HDC dc, const RECT& rc, Ui& ui, bool hot) {
    RoundFill(dc, rc, 8, hot ? ui.cSidebarHover : ui.cContent);
    RoundFrame(dc, rc, 8, ui.cBorder);
    bool running = ui.ctx.engineRunning;
    COLORREF ic = running ? ui.cSuccess : ui.cTextDim;
    // biểu tượng nguồn: nửa vòng cung + nét đứng
    int cx = rc.left + 20, cy = rc.top + (rc.bottom - rc.top) / 2;
    HBRUSH nb = (HBRUSH)GetStockObject(NULL_BRUSH);
    HBRUSH ob = (HBRUSH)SelectObject(dc, nb);
    HPEN p = CreatePen(PS_SOLID, 2, ic);
    HPEN op = (HPEN)SelectObject(dc, p);
    Arc(dc, cx - 7, cy - 8, cx + 7, cy + 8, cx - 7, cy, cx + 7, cy);
    SelectObject(dc, op);
    SelectObject(dc, ob);
    DeleteObject(p);
    IconLine(dc, cx, cy - 8, cx, cy - 1, ic, 2);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, running ? ui.cText : ui.cTextDim);
    HGDIOBJ of = SelectObject(dc, ui.font);
    RECT tr{rc.left + 38, rc.top, rc.right - 8, rc.bottom};
    DrawTextW(dc, running ? L"Tắt bộ gõ" : L"Bật bộ gõ", -1, &tr, DT_VCENTER | DT_SINGLELINE | DT_LEFT);
    SelectObject(dc, of);
}

// Pha màu: trộn color với trắng (t>0) hoặc đen (t<0), t ∈ [-1,1].
static COLORREF Shade(COLORREF c, int t) {
    auto ch = [](int v, int d) {
        v += d;
        return v < 0 ? 0 : v > 255 ? 255 : v;
    };
    int r = GetRValue(c), g = GetGValue(c), b = GetBValue(c);
    int d = t * 255 / 4;
    return RGB(ch(r, d), ch(g, d), ch(b, d));
}

// Nút bấm owner-draw bo góc: primary = nền accent, thường = nền content + viền.
void DrawOwnButton(HDC dc, const RECT& rc, HWND btn, bool hot, Ui& ui) {
    bool primary = g_primaryBtns.count(btn) != 0;
    bool down = (SendMessageW(btn, BM_GETSTATE, 0, 0) & BST_PUSHED) != 0;
    bool disabled = !IsWindowEnabled(btn);
    COLORREF fill, text, border;
    if (disabled) {
        fill = ui.dark ? RGB(45, 48, 55) : RGB(240, 242, 246);
        text = ui.cOff;
        border = fill;
    } else if (primary) {
        fill = down ? Shade(ui.cAccent, -18) : (hot ? Shade(ui.cAccent, 12) : ui.cAccent);
        text = RGB(255, 255, 255);
        border = fill;
    } else {
        // Nút phụ phẳng: xám nhạt, không viền — hover/nhấn đậm dần.
        fill = down ? Shade(ui.cBorder, -30) : (hot ? Shade(ui.cBorder, -12) : ui.cBorder);
        if (!ui.dark)
            fill = down ? RGB(214, 218, 224) : (hot ? RGB(228, 231, 236) : RGB(240, 242, 246));
        if (ui.dark)
            fill = down ? RGB(48, 52, 60) : (hot ? RGB(56, 61, 70) : RGB(45, 48, 55));
        text = ui.cText;
        border = fill;
    }
    RoundFill(dc, rc, SX(7), fill);
    if (border != fill)
        RoundFrame(dc, rc, SX(7), border);
    wchar_t buf[256]{};
    GetWindowTextW(btn, buf, 255);
    SetBkMode(dc, TRANSPARENT);
    SetTextColor(dc, text);
    HGDIOBJ of = SelectObject(dc, primary ? ui.fontBold : ui.font);
    RECT tr{rc.left + 8, rc.top, rc.right - 8, rc.bottom};
    DrawTextW(dc, buf, -1, &tr, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    SelectObject(dc, of);
}

// ---------- Subclass nút owner-draw để bắt hover ----------
LRESULT CALLBACK OdsButtonProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l) {
    if (msg == WM_MOUSEMOVE) {
        if (g_hotItem != hwnd) {
            if (g_hotItem)
                InvalidateRect(g_hotItem, nullptr, TRUE);
            g_hotItem = hwnd;
            InvalidateRect(hwnd, nullptr, TRUE);
        }
        TRACKMOUSEEVENT tme{sizeof(tme), TME_LEAVE, hwnd, 0};
        TrackMouseEvent(&tme);
    } else if (msg == WM_MOUSELEAVE) {
        if (g_hotItem == hwnd) {
            g_hotItem = nullptr;
            InvalidateRect(hwnd, nullptr, TRUE);
        }
    }
    return CallWindowProcW(g_btnProc, hwnd, msg, w, l);
}

static void SubclassOds(HWND btn) {
    if (!g_btnProc)
        g_btnProc = (WNDPROC)GetWindowLongPtrW(btn, GWLP_WNDPROC);
    SetWindowLongPtrW(btn, GWLP_WNDPROC, reinterpret_cast<LONG_PTR>(&OdsButtonProc));
}

// ---------- Cuộn dọc cho cửa sổ trang ----------

struct ScrollCtx {
    HWND parent;
    int max;
    int scroll;
};
static BOOL CALLBACK ScrollExtentProc(HWND c, LPARAM lp) {
    auto* e = (ScrollCtx*)lp;
    if (!IsWindowVisible(c))
        return TRUE;
    RECT r{};
    GetWindowRect(c, &r);
    POINT tl{r.left, r.top}, br{r.right, r.bottom};
    MapWindowPoints(nullptr, e->parent, &tl, 1);
    MapWindowPoints(nullptr, e->parent, &br, 1);
    if (br.y > e->max)
        e->max = br.y;
    return TRUE;
}
static int PageScrollRange(HWND page) {
    ScrollCtx e{page, 0, (int)GetWindowLongPtrW(page, GWLP_USERDATA)};
    EnumChildWindows(page, ScrollExtentProc, (LPARAM)&e);
    RECT rc{};
    GetClientRect(page, &rc);
    int range = e.max + e.scroll - rc.bottom;
    return range > 0 ? range : 0;
}
static void PageUpdateScroll(HWND page) {
    SCROLLINFO si{};
    si.cbSize = sizeof(si);
    si.fMask = SIF_ALL;
    GetScrollInfo(page, SB_VERT, &si);
    int range = PageScrollRange(page);
    RECT rc{};
    GetClientRect(page, &rc);
    si.nMin = 0;
    si.nMax = range;
    si.nPage = rc.bottom;
    si.nPos = (int)GetWindowLongPtrW(page, GWLP_USERDATA);
    if (si.nPos > range) {
        si.nPos = range;
        SetWindowLongPtrW(page, GWLP_USERDATA, range);
    }
    SetScrollInfo(page, SB_VERT, &si, TRUE);
    ShowScrollBar(page, SB_VERT, range > 0);
}
struct MoveCtx {
    HWND page;
    int dy;
};
static BOOL CALLBACK ScrollMoveProc(HWND c, LPARAM lp) {
    auto* m = (MoveCtx*)lp;
    RECT r{};
    GetWindowRect(c, &r);
    POINT pt{r.left, r.top};
    ScreenToClient(m->page, &pt);
    SetWindowPos(c, nullptr, pt.x, pt.y + m->dy, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    return TRUE;
}

// Cuộn trang theo số pixel (dùng chung cho WM_VSCROLL và WM_MOUSEWHEEL).
static void PageScrollBy(HWND page, int dy) {
    int old = (int)GetWindowLongPtrW(page, GWLP_USERDATA);
    int range = PageScrollRange(page);
    int np = old + dy;
    np = np < 0 ? 0 : (np > range ? range : np);
    if (np == old)
        return;
    SetWindowLongPtrW(page, GWLP_USERDATA, np);
    MoveCtx m{page, old - np};
    EnumChildWindows(page, ScrollMoveProc, (LPARAM)&m);
    InvalidateRect(page, nullptr, TRUE);
    PageUpdateScroll(page);
}

// WndProc cho cửa sổ trang: forward WM_COMMAND/WM_NOTIFY/WM_CTLCOLOR* lên cửa sổ chính.
LRESULT CALLBACK PageWndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
    case WM_SIZE: PageUpdateScroll(hwnd); break;
    case WM_SHOWWINDOW:
        if (wParam)
            PageUpdateScroll(hwnd);
        break;
    case WM_VSCROLL: {
        SCROLLINFO si{};
        si.cbSize = sizeof(si);
        si.fMask = SIF_ALL;
        GetScrollInfo(hwnd, SB_VERT, &si);
        int old = si.nPos;
        int range = PageScrollRange(hwnd);
        int np = old;
        switch (LOWORD(wParam)) {
        case SB_LINEUP: np = old - 40; break;
        case SB_LINEDOWN: np = old + 40; break;
        case SB_PAGEUP:
        case SB_PAGEDOWN: {
            RECT rc{};
            GetClientRect(hwnd, &rc);
            np = old + (LOWORD(wParam) == SB_PAGEDOWN ? rc.bottom : -rc.bottom);
            break;
        }
        case SB_TOP: np = 0; break;
        case SB_BOTTOM: np = range; break;
        case SB_THUMBPOSITION:
        case SB_THUMBTRACK: np = si.nTrackPos; break;
        }
        np = np < 0 ? 0 : (np > range ? range : np);
        if (np != old) {
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, np);
            MoveCtx m{hwnd, old - np};
            EnumChildWindows(hwnd, ScrollMoveProc, (LPARAM)&m);
            InvalidateRect(hwnd, nullptr, TRUE);
            PageUpdateScroll(hwnd);
        }
        return 0;
    }
    case WM_MOUSEWHEEL: {
        // Chỉ cuộn trang khi con trỏ nằm trên nền trang, không phải control con.
        POINT pt{GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam)};
        HWND hit = WindowFromPoint(pt);
        if (hit == hwnd) {
            int notches = GET_WHEEL_DELTA_WPARAM(wParam) / WHEEL_DELTA;
            int steps = notches < 0 ? -notches : notches;
            if (steps > 5)
                steps = 5;
            for (int i = 0; i < steps; i++)
                PageScrollBy(hwnd, notches < 0 ? 40 : -40);
            return 0;
        }
        break;
    }
    case WM_COMMAND:
    case WM_NOTIFY:
    case WM_DRAWITEM:
    case WM_CTLCOLORSTATIC:
    case WM_CTLCOLORBTN:
    case WM_CTLCOLOREDIT:
    case WM_CTLCOLORLISTBOX:
        if (g_ui && g_ui->window)
            return SendMessageW(g_ui->window, msg, wParam, lParam);
        break;
    }
    return DefWindowProcW(hwnd, msg, wParam, lParam);
}

void UpdateVEToggle() {
    if (!g_ui || !g_ui->window)
        return;
    HWND pill = GetDlgItem(g_ui->window, ID_MODE_PILL);
    HWND pwr = GetDlgItem(g_ui->window, ID_POWER_BTN);
    if (pill)
        InvalidateRect(pill, nullptr, TRUE);
    if (pwr)
        InvalidateRect(pwr, nullptr, TRUE);
    for (auto& kv : g_navButtons)
        InvalidateRect(kv.second, nullptr, TRUE);
}

void SwitchPage(Ui& ui, int id) {
    ui.ShowPage(id);
    for (auto& kv : g_navButtons)
        InvalidateRect(kv.second, nullptr, TRUE);
}

static void LayoutUi(Ui& ui, int w, int h) {
    const int sideW = SX(168), statusH = SX(24);
    SetWindowPos(ui.navPanel, nullptr, 0, 0, sideW, h - statusH, SWP_NOZORDER);
    SetWindowPos(ui.content, nullptr, sideW, 0, w - sideW, h - statusH, SWP_NOZORDER);
    SetWindowPos(ui.statusBar, nullptr, 0, h - statusH, w, statusH, SWP_NOZORDER);
    int y = SX(56);
    for (int i = 0; i < PAGE_COUNT; i++) {
        HWND b = g_navButtons[NAV_BASE + i];
        if (b)
            SetWindowPos(b, nullptr, SX(8), y, sideW - SX(16), SX(26), SWP_NOZORDER);
        y += SX(28);
    }
    HWND pill = GetDlgItem(ui.window, ID_MODE_PILL);
    HWND pwr = GetDlgItem(ui.window, ID_POWER_BTN);
    if (pill)
        SetWindowPos(pill, nullptr, SX(10), h - statusH - SX(66), sideW - SX(20), SX(28), SWP_NOZORDER);
    if (pwr)
        SetWindowPos(pwr, nullptr, SX(10), h - statusH - SX(32), sideW - SX(20), SX(28), SWP_NOZORDER);
    RECT rc{};
    GetClientRect(ui.content, &rc);
    for (auto& kv : ui.pages) {
        SetWindowPos(kv.second, nullptr, 0, 0, rc.right, rc.bottom, SWP_NOZORDER);
    }
}

LRESULT CALLBACK MainWndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    Ui& ui = *g_ui;
    switch (msg) {
    case WM_CREATE: break;
    case WM_GETMINMAXINFO: {
        MINMAXINFO* mmi = (MINMAXINFO*)lParam;
        mmi->ptMinTrackSize.x = SX(620);
        mmi->ptMinTrackSize.y = SX(400);
        return 0;
    }
    case WM_SIZE: LayoutUi(ui, LOWORD(lParam), HIWORD(lParam)); return 0;
    case WM_CTLCOLORSTATIC:
    case WM_CTLCOLORBTN: {
        HDC dc = (HDC)wParam;
        HWND ctl = (HWND)lParam;
        HBRUSH bg = ui.brushContent;
        COLORREF tc = ui.dark ? RGB(230, 230, 230) : RGB(30, 30, 30);
        if (g_accentBars.count(ctl)) {
            SetBkColor(dc, ui.cAccent);
            SetTextColor(dc, ui.cAccent);
            return (LRESULT)ui.brushAccent;
        }
        if (ctl == ui.navPanel || GetParent(ctl) == ui.navPanel) {
            bg = ui.brushNav;
            tc = ui.cText;
        } else if (ctl == ui.statusBar) {
            bg = ui.brushBg;
            tc = ui.cTextDim;
        } else if (ctl == ui.content) {
            bg = ui.brushContent;
        }
        if (g_dimLabels.count(ctl))
            tc = ui.cTextDim;
        SetBkColor(dc, ui.dark ? RGB(30, 30, 30) : RGB(245, 246, 248));
        SetTextColor(dc, tc);
        return (LRESULT)bg;
    }
    case WM_CTLCOLOREDIT:
    case WM_CTLCOLORLISTBOX: {
        HDC dc = (HDC)wParam;
        SetBkColor(dc, ui.dark ? RGB(45, 48, 55) : RGB(255, 255, 255));
        SetTextColor(dc, ui.dark ? RGB(230, 230, 230) : RGB(30, 30, 30));
        return (LRESULT)ui.brushEdit;
    }
    case WM_DRAWITEM: {
        DRAWITEMSTRUCT* dis = (DRAWITEMSTRUCT*)lParam;
        int id = dis->CtlID;
        if (id >= NAV_BASE && id < NAV_BASE + PAGE_COUNT) {
            int page = id - NAV_BASE;
            DrawNavItem(dis->hDC, dis->rcItem, page, page == ui.currentPage, dis->hwndItem == g_hotItem, ui);
            return TRUE;
        }
        if (id == ID_MODE_PILL) {
            DrawModePill(dis->hDC, dis->rcItem, ui);
            return TRUE;
        }
        if (id == ID_POWER_BTN) {
            DrawPowerBtn(dis->hDC, dis->rcItem, ui, dis->hwndItem == g_hotItem);
            return TRUE;
        }
        if (dis->CtlType == ODT_BUTTON && g_toggleRows.count(dis->hwndItem)) {
            DrawToggleRow(dis->hDC, dis->rcItem, dis->hwndItem, dis->hwndItem == g_hotItem, ui);
            return TRUE;
        }
        if (dis->CtlType == ODT_BUTTON && g_ownBtns.count(dis->hwndItem)) {
            DrawOwnButton(dis->hDC, dis->rcItem, dis->hwndItem, dis->hwndItem == g_hotItem, ui);
            return TRUE;
        }
        break;
    }
    case WM_COMMAND: {
        int id = LOWORD(wParam);
        int code = HIWORD(wParam);
        if (code == BN_CLICKED && g_ui) {
            HWND btn = GetDlgItem(g_ui->window, id);
            if (!btn) { // tìm trong content
                btn = GetDlgItem(g_ui->content, id);
                HWND child = GetWindow(g_ui->content, GW_CHILD);
                while (child && !btn) {
                    btn = GetDlgItem(child, id);
                    child = GetWindow(child, GW_HWNDNEXT);
                }
            }
            if (btn && g_toggleRows.count(btn)) {
                g_toggleState[btn] = !g_toggleState[btn];
                InvalidateRect(btn, nullptr, TRUE);
            }
        }
        if (code == BN_CLICKED && id == ID_MODE_PILL) {
            if (ui.ctx.hook)
                ui.ctx.hook->Toggle();
            else
                ui.ctx.settings.Vietnamese = !ui.ctx.settings.Vietnamese;
            ui.Save();
            UpdateVEToggle();
            RefreshTrayState(ui.ctx);
            return 0;
        }
        if (code == BN_CLICKED && id == ID_POWER_BTN) {
            if (ui.ctx.OnEngineToggled)
                ui.ctx.OnEngineToggled();
            UpdateVEToggle();
            return 0;
        }
        if (code == BN_CLICKED && id >= NAV_BASE && id < NAV_BASE + PAGE_COUNT) {
            SwitchPage(ui, id - NAV_BASE);
            return 0;
        }
        auto it = ui.commands.find(id);
        if (it != ui.commands.end()) {
            it->second();
            return 0;
        }
        break;
    }
    case WM_APP + 1: // trạng thái bộ gõ đổi → cập nhật pill + tray
        UpdateVEToggle();
        RefreshTrayState(ui.ctx);
        return 0;
    case WM_APP + 2: { // yêu cầu chuyển mã clipboard (từ hook, đã post sang UI thread)
        bool ok = ConvertClipboardText(ui.ctx.settings, ui.ctx.settings.ConvertMode);
        TrayBalloon(L"ICTC Key", ok ? L"Đã chuyển mã nội dung clipboard." : L"Clipboard không có văn bản.");
        return 0;
    }
    case WM_CLOSE:
        if (ui.ctx.settings.CloseToTray && ui.ctx.engineRunning) {
            ShowWindow(hwnd, SW_HIDE);
            return 0;
        }
        DestroyWindow(hwnd);
        return 0;
    case WM_DESTROY: {
        WINDOWPLACEMENT wp{};
        wp.length = sizeof(wp);
        if (GetWindowPlacement(hwnd, &wp) && wp.showCmd != SW_SHOWMINIMIZED) {
            RECT r = wp.rcNormalPosition;
            ui.ctx.settings.WinX = r.left;
            ui.ctx.settings.WinY = r.top;
            ui.ctx.settings.WinW = r.right - r.left;
            ui.ctx.settings.WinH = r.bottom - r.top;
            ui.ctx.settings.Save();
        }
        PostQuitMessage(0);
        return 0;
    }
    }
    return DefWindowProcW(hwnd, msg, wParam, lParam);
}

// Title bar tối theo theme (Windows 10 1809+; nạp động để không cần dwmapi.lib).
static void SetDarkTitleBar(HWND hwnd, bool dark) {
    static auto dwmSet = []() -> decltype(&DwmSetWindowAttribute) {
        HMODULE m = LoadLibraryW(L"dwmapi.dll");
        return m ? (decltype(&DwmSetWindowAttribute))GetProcAddress(m, "DwmSetWindowAttribute") : nullptr;
    }();
    if (!dwmSet || !hwnd)
        return;
    BOOL v = dark ? TRUE : FALSE;
    // DWMWA_USE_IMMERSIVE_DARK_MODE = 20 (bản mới), 19 (Windows 10 cũ).
    if (dwmSet(hwnd, 20, &v, sizeof(v)) != 0)
        dwmSet(hwnd, 19, &v, sizeof(v));
}

void ApplyTheme(Ui& ui) {
    ui.dark = ui.ctx.settings.ThemeMode == 2;
    bool d = ui.dark;
    ui.cAccent = d ? RGB(76, 163, 255) : RGB(0, 110, 210);
    ui.cAccentSoft = d ? RGB(30, 48, 70) : RGB(219, 236, 253);
    ui.cSidebar = d ? RGB(27, 29, 33) : RGB(247, 248, 250);
    ui.cSidebarHover = d ? RGB(38, 41, 47) : RGB(238, 241, 245);
    ui.cSidebarSel = d ? RGB(38, 58, 82) : RGB(219, 236, 253);
    ui.cText = d ? RGB(230, 232, 236) : RGB(32, 33, 36);
    ui.cTextDim = d ? RGB(150, 156, 166) : RGB(110, 115, 125);
    ui.cContent = d ? RGB(31, 33, 38) : RGB(255, 255, 255);
    ui.cStatus = d ? RGB(27, 29, 33) : RGB(247, 248, 250);
    ui.cBorder = d ? RGB(55, 60, 68) : RGB(222, 226, 232);
    ui.cSuccess = d ? RGB(74, 222, 128) : RGB(16, 124, 65);
    ui.cWarn = d ? RGB(251, 191, 36) : RGB(180, 110, 0);
    ui.cOff = d ? RGB(90, 96, 108) : RGB(120, 130, 145);

    if (ui.brushBg)
        DeleteObject(ui.brushBg);
    if (ui.brushNav)
        DeleteObject(ui.brushNav);
    if (ui.brushContent)
        DeleteObject(ui.brushContent);
    if (ui.brushEdit)
        DeleteObject(ui.brushEdit);
    if (ui.brushBtn)
        DeleteObject(ui.brushBtn);
    if (ui.brushHeader)
        DeleteObject(ui.brushHeader);
    if (ui.brushAccent)
        DeleteObject(ui.brushAccent);
    ui.brushBg = CreateSolidBrush(ui.cStatus);
    ui.brushNav = CreateSolidBrush(ui.cSidebar);
    ui.brushContent = CreateSolidBrush(ui.cContent);
    ui.brushEdit = CreateSolidBrush(d ? RGB(45, 48, 55) : RGB(255, 255, 255));
    ui.brushBtn = CreateSolidBrush(ui.cContent);
    ui.brushHeader = CreateSolidBrush(ui.cContent);
    ui.brushAccent = CreateSolidBrush(ui.cAccent);
    if (ui.window) {
        SetClassLongPtrW(ui.window, GCLP_HBRBACKGROUND, (LONG_PTR)ui.brushBg);
        for (auto& kv : ui.pages)
            if (kv.second)
                SetClassLongPtrW(kv.second, GCLP_HBRBACKGROUND, (LONG_PTR)ui.brushContent);
        SetDarkTitleBar(ui.window, d);
    }
    InvalidateRect(ui.window, nullptr, TRUE);
}

void ShowSettingsWindow(AppContext& ctx) {
    if (g_ui) {
        ShowWindow(g_ui->window, SW_SHOW);
        SetForegroundWindow(g_ui->window);
        return;
    }
    Ui* ui = new Ui{ctx};
    g_ui = ui;

    INITCOMMONCONTROLSEX icc{sizeof(icc), ICC_STANDARD_CLASSES | ICC_BAR_CLASSES};
    InitCommonControlsEx(&icc);

    // DPI thật của hệ thống (96 = 100%). Kích thước font/layout tính theo tỉ lệ này
    // để chữ sắc nét trên màn hình hiDPI thay vì bị Windows kéo giãn bitmap.
    UINT dpi = 96;
    if (auto fn = (UINT(WINAPI*)())GetProcAddress(GetModuleHandleW(L"user32.dll"), "GetDpiForSystem"))
        dpi = fn();
    g_dpiScale = (float)dpi / 96.0f;
    if (g_dpiScale <= 0.5f || g_dpiScale > 4.0f)
        g_dpiScale = 1.0f;
    int f14 = -(int)(14 * g_dpiScale + 0.5f), f22 = -(int)(22 * g_dpiScale + 0.5f),
        f12 = -(int)(12 * g_dpiScale + 0.5f);
    // "Segoe UI Variable" (Win11) tự fallback về Segoe UI trên Win10.
    const wchar_t* uiFont = L"Segoe UI Variable Text";

    ui->font = CreateFontW(f14, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                           CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, uiFont);
    ui->fontBold =
        CreateFontW(f14, 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                    CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, uiFont);
    ui->fontTitle =
        CreateFontW(f22, 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                    CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, uiFont);
    ui->fontSmall =
        CreateFontW(f12, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                    CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, uiFont);

    ApplyTheme(*ui);

    WNDCLASSW wc{};
    wc.lpfnWndProc = MainWndProc;
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    wc.hbrBackground = ui->brushBg;
    wc.lpszClassName = L"ICTCKeySettings";
    wc.hIcon = (HICON)LoadImageW(wc.hInstance, MAKEINTRESOURCEW(1), IMAGE_ICON, 0, 0, LR_DEFAULTSIZE);
    if (!wc.hIcon)
        wc.hIcon = AppIcon();
    RegisterClassW(&wc);

    WNDCLASSW pwc{};
    pwc.lpfnWndProc = PageWndProc;
    pwc.hInstance = wc.hInstance;
    pwc.hbrBackground = ui->brushContent;
    pwc.lpszClassName = L"ICTCKeyPage";
    RegisterClassW(&pwc);

    HWND hwnd = CreateWindowExW(0, wc.lpszClassName, L"ICTC Key", WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN,
                                CW_USEDEFAULT, CW_USEDEFAULT, SX(720), SX(480), nullptr, nullptr,
                                wc.hInstance, nullptr);
    ui->window = hwnd;
    ctx.mainWindow = hwnd;
    if (ctx.settings.WinW >= 640 && ctx.settings.WinH >= 480) {
        SetWindowPos(hwnd, nullptr, ctx.settings.WinX, ctx.settings.WinY, ctx.settings.WinW,
                     ctx.settings.WinH, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    ui->navPanel = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | WS_VISIBLE, 0, 0, SX(168), SX(456), hwnd,
                                   (HMENU)(INT_PTR)ID_NAVPANEL, wc.hInstance, nullptr);
    ui->content = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_NOTIFY, SX(168), 0, SX(552),
                                  SX(456), hwnd, (HMENU)(INT_PTR)ID_CONTENT, wc.hInstance, nullptr);
    ui->statusBar = CreateWindowExW(0, L"STATIC", L"Sẵn sàng — mọi thay đổi được lưu tự động",
                                    WS_CHILD | WS_VISIBLE | SS_LEFT | SS_CENTERIMAGE, 0, SX(456), SX(720),
                                    SX(24), hwnd, (HMENU)(INT_PTR)ID_STATUSBAR, wc.hInstance, nullptr);
    SendMessageW(ui->statusBar, WM_SETFONT, (WPARAM)ui->fontSmall, TRUE);

    // Đầu sidebar: tên ứng dụng (con của navPanel để ăn màu nền sidebar).
    HWND appTitle = CreateWindowExW(0, L"STATIC", L"ICTC Key", WS_CHILD | WS_VISIBLE | SS_LEFT, SX(14), SX(8),
                                    SX(140), SX(30), ui->navPanel, nullptr, wc.hInstance, nullptr);
    SendMessageW(appTitle, WM_SETFONT, (WPARAM)ui->fontTitle, TRUE);
    MkHint(*ui, ui->navPanel, L"Bộ gõ tiếng Việt", 14, 40, 140);

    // Nav buttons owner-draw.
    for (int i = 0; i < PAGE_COUNT; i++) {
        HWND b = CreateWindowExW(0, L"BUTTON", PageDefs[i].Title, WS_CHILD | WS_VISIBLE | BS_OWNERDRAW, SX(8),
                                 SX(56) + i * SX(28), SX(152), SX(26), hwnd, (HMENU)(INT_PTR)(NAV_BASE + i),
                                 wc.hInstance, nullptr);
        SubclassOds(b);
        g_navButtons[NAV_BASE + i] = b;
    }

    // Nút chuyển chế độ + nguồn ở đáy sidebar.
    HWND pill = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | WS_VISIBLE | BS_OWNERDRAW, SX(10), SX(394),
                                SX(148), SX(28), hwnd, (HMENU)(INT_PTR)ID_MODE_PILL, wc.hInstance, nullptr);
    SubclassOds(pill);
    HWND pwr = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | WS_VISIBLE | BS_OWNERDRAW, SX(10), SX(428),
                               SX(148), SX(28), hwnd, (HMENU)(INT_PTR)ID_POWER_BTN, wc.hInstance, nullptr);
    SubclassOds(pwr);

    // Tạo các trang.
    ui->pages[PAGE_INPUT] = BuildInputPage(*ui);
    ui->pages[PAGE_KEYS] = BuildKeysPage(*ui);
    ui->pages[PAGE_MACRO] = BuildMacroPage(*ui);
    ui->pages[PAGE_APPS] = BuildAppsPage(*ui);
    ui->pages[PAGE_CONVERT] = BuildConvertPage(*ui);
    ui->pages[PAGE_SNIPPETS] = BuildSnippetsPage(*ui);
    ui->pages[PAGE_REVIEW] = BuildReviewPage(*ui);
    ui->pages[PAGE_SYSTEM] = BuildSystemPage(*ui);
    ui->pages[PAGE_ABOUT] = BuildAboutPage(*ui);
    ui->pages[PAGE_SYMBOLS] = BuildSymbolsPage(*ui);

    for (auto& kv : ui->pages) {
        ShowWindow(kv.second, SW_HIDE);
    }
    SwitchPage(*ui, PAGE_INPUT);
    UpdateVEToggle();

    if (ctx.settings.StartMinimized)
        ShowWindow(hwnd, SW_HIDE);
    else
        ShowWindow(hwnd, SW_SHOW);
    UpdateWindow(hwnd);
    RECT rc{};
    GetClientRect(hwnd, &rc);
    LayoutUi(*ui, rc.right, rc.bottom);
}

void HideSettingsWindow() {
    if (g_ui && g_ui->window)
        DestroyWindow(g_ui->window);
}

} // namespace ictckey
