#include "ui_internal.h"
#include "engine.h"
#include "convert.h"

#include <windows.h>
#include <cwctype>

namespace ictckey {

// ID control: trang * 1000 + n
static constexpr int ID_METHOD = 1, ID_MODERN = 2, ID_SPELL = 3, ID_AUTOCAPS = 4, ID_SMART = 5, ID_FREE = 6,
                     ID_DECOMP = 7, ID_OFFNONUS = 8, ID_MACRO = 9, ID_MACRO_EN = 10, ID_QUICK = 11,
                     ID_TEST = 12;

static HWND g_testEdit = nullptr;
static VietEngine g_testEngine;

static void SyncTestEngine(Ui& ui) {
    InputSettings& s = ui.ctx.settings;
    g_testEngine.Method = (InputMethod)s.Method;
    g_testEngine.ModernTone = s.ModernTone;
    g_testEngine.AllowFreeLetters = s.FreeLetters;
    g_testEngine.Decomposed = s.Decomposed;
    g_testEngine.QuickTelex = s.QuickTelex;
    wchar_t keys[TA_COUNT];
    for (int i = 0; i < TA_COUNT && i < (int)s.TelexKeys.size(); i++)
        keys[i] = s.TelexKeys[i];
    g_testEngine.SetTelexKeys(keys);
}

HWND BuildInputPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    SyncTestEngine(ui);

    int y = 16;
    MkHeader(ui, page, L"Kiểu gõ", 16, y, 400);
    HWND combo = MkCombo(ui, page, 16, y + 24, 220, 200, PAGE_INPUT * 1000 + ID_METHOD);
    SendMessageW(combo, CB_ADDSTRING, 0, (LPARAM)L"Telex");
    SendMessageW(combo, CB_ADDSTRING, 0, (LPARAM)L"VNI");
    SendMessageW(combo, CB_ADDSTRING, 0, (LPARAM)L"Telex đơn giản");
    SendMessageW(combo, CB_SETCURSEL, s.Method, 0);
    ui.On(PAGE_INPUT * 1000 + ID_METHOD, [&, combo]() {
        s.Method = (int)SendMessageW(combo, CB_GETCURSEL, 0, 0);
        SyncTestEngine(ui);
        ui.Save();
    });

    y += 56;
    MkHeader(ui, page, L"Tính năng", 16, y, 400);
    y += 26;
    struct {
        int id;
        const wchar_t* text;
        bool* field;
    } opts[] = {
        {ID_MODERN, L"Dấu thanh kiểu mới (oà, uý, uyên)", &s.ModernTone},
        {ID_SPELL, L"Tự khôi phục từ sai chính tả", &s.SpellRestore},
        {ID_AUTOCAPS, L"Tự viết hoa đầu câu", &s.AutoCaps},
        {ID_SMART, L"Ghi nhớ Việt/Anh theo ứng dụng", &s.SmartSwitch},
        {ID_FREE, L"Cho phép f, j, w, z làm phụ âm", &s.FreeLetters},
        {ID_DECOMP, L"Bảng mã Unicode tổ hợp (NFD)", &s.Decomposed},
        {ID_OFFNONUS, L"Tắt khi bàn phím không phải US", &s.OffNonUs},
        {ID_QUICK, L"Gõ nhanh (cc→ch, gg→gi, nn→ng...)", &s.QuickTelex},
        {ID_MACRO, L"Bật gõ tắt", &s.MacroEnabled},
        {ID_MACRO_EN, L"Gõ tắt khi đang tắt tiếng Việt", &s.MacroInEnglish},
    };
    // Xếp 2 cột để tiết kiệm chiều cao.
    const int ROWS = 5;
    for (int i = 0; i < 10; i++) {
        int cx = 16 + (i / ROWS) * 268;
        int cy = y + (i % ROWS) * 26;
        auto& o = opts[i];
        MkCheck(ui, page, o.text, cx, cy, 256, 22, PAGE_INPUT * 1000 + o.id, *o.field);
        ui.On(PAGE_INPUT * 1000 + o.id, [&, page, o]() {
            bool v =
                SendMessageW(GetDlgItem(page, PAGE_INPUT * 1000 + o.id), BM_GETCHECK, 0, 0) == BST_CHECKED;
            *o.field = v;
            SyncTestEngine(ui);
            ui.Save();
        });
    }
    y += ROWS * 26 + 10;

    MkHeader(ui, page, L"Gõ thử", 16, y, 400);
    y += 24;
    g_testEdit = MkEdit(ui, page, L"", 16, y, 504, 96, PAGE_INPUT * 1000 + ID_TEST, true, false);
    MkButton(ui, page, L"Cập nhật xem trước", 16, y + 104, 140, 26, PAGE_INPUT * 1000 + 98);
    ui.On(PAGE_INPUT * 1000 + 98, [&]() {
        wchar_t buf[4096];
        GetWindowTextW(g_testEdit, buf, 4096);
        SyncTestEngine(ui);
        g_testEngine.Reset();
        for (const wchar_t* p = buf; *p; p++)
            g_testEngine.Feed(*p);
        SetWindowTextW(g_testEdit, g_testEngine.Shown.c_str());
    });
    MkLabel(ui, page, L"Gõ latin vào ô rồi bấm Cập nhật để xem kết quả.", 170, y + 140, 340, 20);

    return page;
}

// ---------- Phím tắt ----------

static constexpr int K_SWMODS = 1, K_SKEY = 2, K_CEN = 3, K_CMODS = 4, K_CKEY = 5, K_CMODE = 6, K_BEEP = 7;

static void FillVkCombo(HWND combo, int current) {
    SendMessageW(combo, CB_RESETCONTENT, 0, 0);
    for (int i = 0; i < VkCount; i++)
        SendMessageW(combo, CB_ADDSTRING, 0, (LPARAM)VkNames[i]);
    for (int i = 0; i < VkCount; i++)
        if (VkValues[i] == current) {
            SendMessageW(combo, CB_SETCURSEL, i, 0);
            return;
        }
    SendMessageW(combo, CB_SETCURSEL, 0, 0);
}

HWND BuildKeysPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_KEYS * 1000;
    const wchar_t* modNames[4] = {L"Ctrl", L"Shift", L"Alt", L"Win"};

    // Hai cột: trái = đổi Việt/Anh, phải = chuyển mã clipboard.
    const int LX = 16, RX = 284, CW = 236;
    int y = 16;

    MkHeader(ui, page, L"Đổi Việt/Anh", LX, y, CW);
    MkHeader(ui, page, L"Chuyển mã clipboard", RX, y, CW);
    y += 28;

    // --- Cột trái ---
    MkLabel(ui, page, L"Giữ tổ hợp:", LX, y + 4, 80, 20);
    // 2×2 để "Shift" không bị cắt chữ.
    const int modIds[4] = {base + K_SWMODS * 10, base + K_SWMODS * 10 + 1, base + K_SWMODS * 10 + 2,
                           base + K_SWMODS * 10 + 3};
    for (int i = 0; i < 4; i++) {
        bool on = (s.SwitchMods & (1 << i)) != 0;
        MkCheck(ui, page, modNames[i], LX + 84 + (i % 2) * 96, y + (i / 2) * 26, 92, 22, modIds[i], on);
        ui.On(modIds[i], [&, page, modIds]() {
            int mods = 0;
            for (int j = 0; j < 4; j++)
                if (SendMessageW(GetDlgItem(page, modIds[j]), BM_GETCHECK, 0, 0) == BST_CHECKED)
                    mods |= 1 << j;
            s.SwitchMods = mods;
            ui.Save();
        });
    }
    y += 60;
    MkLabel(ui, page, L"phím:", LX, y + 4, 44, 20);
    HWND keyCombo = MkCombo(ui, page, LX + 48, y, CW - 48, 200, base + K_SKEY);
    FillVkCombo(keyCombo, s.SwitchKey);
    ui.On(base + K_SKEY, [&, keyCombo]() {
        int sel = (int)SendMessageW(keyCombo, CB_GETCURSEL, 0, 0);
        s.SwitchKey = sel >= 0 ? VkValues[sel] : 0;
        ui.Save();
    });
    y += 30;
    MkCheck(ui, page, L"Âm thanh khi chuyển", LX, y, CW, 22, base + K_BEEP, s.Beep);
    ui.On(base + K_BEEP, [&, page]() {
        s.Beep = SendMessageW(GetDlgItem(page, base + K_BEEP), BM_GETCHECK, 0, 0) == BST_CHECKED;
        ui.Save();
    });

    // --- Cột phải ---
    int ry = 72; // ngang hàng với "Giữ tổ hợp" cột trái (header + checkbox Bật)
    MkCheck(ui, page, L"Bật phím tắt", RX, 44, CW, 22, base + K_CEN, s.ConvertEnabled);
    ui.On(base + K_CEN, [&, page]() {
        s.ConvertEnabled = SendMessageW(GetDlgItem(page, base + K_CEN), BM_GETCHECK, 0, 0) == BST_CHECKED;
        ui.Save();
    });
    MkLabel(ui, page, L"Giữ tổ hợp:", RX, ry + 4, 80, 20);
    for (int i = 0; i < 4; i++) {
        bool on = (s.ConvertMods & (1 << i)) != 0;
        MkCheck(ui, page, modNames[i], RX + 84 + (i % 2) * 72, ry + (i / 2) * 26, 68, 22,
                base + K_CMODS * 10 + i, on);
        ui.On(base + K_CMODS * 10 + i, [&, page]() {
            int mods = 0;
            int ids[4] = {base + K_CMODS * 10, base + K_CMODS * 10 + 1, base + K_CMODS * 10 + 2,
                          base + K_CMODS * 10 + 3};
            for (int j = 0; j < 4; j++)
                if (SendMessageW(GetDlgItem(page, ids[j]), BM_GETCHECK, 0, 0) == BST_CHECKED)
                    mods |= 1 << j;
            s.ConvertMods = mods;
            ui.Save();
        });
    }
    ry += 60;
    MkLabel(ui, page, L"phím:", RX, ry + 4, 44, 20);
    HWND ckeyCombo = MkCombo(ui, page, RX + 48, ry, CW - 48, 200, base + K_CKEY);
    FillVkCombo(ckeyCombo, s.ConvertKey);
    ui.On(base + K_CKEY, [&, ckeyCombo]() {
        int sel = (int)SendMessageW(ckeyCombo, CB_GETCURSEL, 0, 0);
        s.ConvertKey = sel >= 0 ? VkValues[sel] : 0;
        ui.Save();
    });
    ry += 30;
    MkLabel(ui, page, L"Chế độ:", RX, ry + 4, 50, 20);
    HWND modeCombo = MkCombo(ui, page, RX + 54, ry, CW - 54, 200, base + K_CMODE);
    for (int i = 0; i < 7; i++)
        SendMessageW(modeCombo, CB_ADDSTRING, 0, (LPARAM)ConvertModeNames[i]);
    SendMessageW(modeCombo, CB_SETCURSEL, s.ConvertMode, 0);
    ui.On(base + K_CMODE, [&, modeCombo]() {
        int sel = (int)SendMessageW(modeCombo, CB_GETCURSEL, 0, 0);
        s.ConvertMode = sel >= 0 ? sel : 0;
        ui.Save();
    });

    MkHint(ui, page,
           L"Mặc định: Ctrl+Shift+U để chuyển mã clipboard. Bỏ trống phím = chỉ dùng tổ hợp bổ trợ.", 16, 190,
           504, 36);

    // Tùy biến phím Telex (11 tác vụ, giống keymap.txt của UniKey).
    int ty = 234;
    MkHeader(ui, page, L"Tùy biến phím Telex", 16, ty, 500,
             L"Chỉ áp dụng cho Telex / Telex đơn giản. Mỗi tác vụ gán 1 phím a-z, không trùng nhau.");
    ty += 50;
    {
        if (s.TelexKeys.size() != 11)
            s.TelexKeys = {L'z', L's', L'f', L'r', L'x', L'j', L'a', L'e', L'o', L'w', L'd'};
        static const wchar_t* ActNames[TA_COUNT] = {L"Bỏ dấu", L"Sắc",         L"Huyền", L"Hỏi",
                                                    L"Ngã",    L"Nặng",        L"Mũ â",  L"Mũ ê",
                                                    L"Mũ ô",   L"Móc (ă ơ ư)", L"Gạch đ"};
        const int KBASE = 60, KROWS = 6;
        for (int i = 0; i < TA_COUNT; i++) {
            int cx = 16 + (i / KROWS) * 268;
            int cy = ty + (i % KROWS) * 26;
            MkLabel(ui, page, ActNames[i], cx, cy + 3, 96, 20);
            HWND kc = MkCombo(ui, page, cx + 100, cy, 72, 200, base + KBASE + i);
            for (wchar_t ch = L'a'; ch <= L'z'; ch++) {
                wchar_t one[2] = {ch, 0};
                SendMessageW(kc, CB_ADDSTRING, 0, (LPARAM)one);
            }
            wchar_t cur = (wchar_t)towlower(s.TelexKeys[i]);
            int sel = cur >= L'a' && cur <= L'z' ? cur - L'a' : 25;
            SendMessageW(kc, CB_SETCURSEL, sel, 0);
            ui.On(base + KBASE + i, [&, kc, i]() {
                int s2 = (int)SendMessageW(kc, CB_GETCURSEL, 0, 0);
                if (s2 < 0 || s2 > 25)
                    return;
                wchar_t nk = (wchar_t)(L'a' + s2);
                for (int j = 0; j < TA_COUNT; j++) {
                    if (j == i)
                        continue;
                    if ((wchar_t)towlower(s.TelexKeys[j]) == nk) {
                        MessageBoxW(ui.window, L"Phím này đã được gán cho tác vụ khác.", L"ICTC Key",
                                    MB_ICONWARNING);
                        int back = (int)(towlower(s.TelexKeys[i]) - L'a');
                        SendMessageW(kc, CB_SETCURSEL, back >= 0 && back < 26 ? back : 25, 0);
                        return;
                    }
                }
                s.TelexKeys[i] = nk;
                SyncTestEngine(ui);
                ui.Save();
            });
        }
    }

    return page;
}

} // namespace ictckey
