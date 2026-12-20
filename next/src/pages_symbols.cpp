#include "ui_internal.h"
#include "settings.h"
#include "json.h"

#include <windows.h>
#include <commdlg.h>
#include <cwctype>
#include <algorithm>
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
static void SetEditText(HWND h, const std::wstring& s) {
    SetWindowTextW(h, s.c_str());
}

static bool OpenFileDlg(HWND owner, wchar_t* buf, size_t cch, bool save, const wchar_t* filter,
                        const wchar_t* defExt) {
    OPENFILENAMEW ofn{};
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = owner;
    ofn.lpstrFile = buf;
    ofn.nMaxFile = (DWORD)cch;
    ofn.lpstrFilter = filter;
    ofn.lpstrDefExt = defExt;
    ofn.Flags = OFN_PATHMUSTEXIST | (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST);
    return save ? GetSaveFileNameW(&ofn) : GetOpenFileNameW(&ofn);
}

struct SymbolPageState {
    HWND list = nullptr, keyEdit = nullptr, valEdit = nullptr, search = nullptr;
    std::vector<std::wstring> ordered;
    Ui* ui = nullptr;
    InputSettings* s = nullptr;
};

static bool SymContains(const std::wstring& hay, const std::wstring& needle) {
    if (needle.empty())
        return true;
    std::wstring h = hay, n = needle;
    std::transform(h.begin(), h.end(), h.begin(), ::towlower);
    std::transform(n.begin(), n.end(), n.begin(), ::towlower);
    return h.find(n) != std::wstring::npos;
}

static void SymbolsReload(SymbolPageState* st) {
    InputSettings& s = *st->s;
    std::wstring f = GetEditText(st->search);
    SendMessageW(st->list, LB_RESETCONTENT, 0, 0);
    st->ordered.clear();
    for (auto& kv : s.Symbols) {
        if (!SymContains(kv.first, f) && !SymContains(kv.second, f))
            continue;
        st->ordered.push_back(kv.first);
    }
    std::sort(st->ordered.begin(), st->ordered.end());
    for (auto& k : st->ordered) {
        std::wstring shown = k + L"  →  " + s.Symbols[k];
        if (shown.size() > 60)
            shown = shown.substr(0, 57) + L"...";
        SendMessageW(st->list, LB_ADDSTRING, 0, (LPARAM)shown.c_str());
    }
}

static std::wstring SymbolSelectedKey(SymbolPageState* st) {
    int sel = (int)SendMessageW(st->list, LB_GETCURSEL, 0, 0);
    return sel >= 0 && sel < (int)st->ordered.size() ? st->ordered[sel] : L"";
}

HWND BuildSymbolsPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_SYMBOLS * 1000;
    const int ID_LIST = 1, ID_KEY = 2, ID_VAL = 3, ID_ADD = 4, ID_DEL = 5, ID_RESET = 6, ID_ENABLED = 7,
              ID_SEARCH = 8, ID_IMPORT = 9, ID_EXPORT = 10;

    auto* st = new SymbolPageState();
    st->ui = &ui;
    st->s = &s;

    MkCheck(ui, page, L"Bật ký hiệu nhanh", 16, 12, 200, 22, base + ID_ENABLED, s.SymbolsEnabled);
    ui.On(base + ID_ENABLED, [&, page]() {
        s.SymbolsEnabled =
            SendMessageW(GetDlgItem(page, base + ID_ENABLED), BM_GETCHECK, 0, 0) == BST_CHECKED;
        ui.Save();
    });
    st->search = MkEdit(ui, page, L"", 230, 12, 290, 24, base + ID_SEARCH);
    MkHint(ui, page, L"Gõ chuỗi ký hiệu là thay thế ngay (vd: -> thành →, (c) thành ©).", 16, 40, 504, 16);

    st->list = MkList(ui, page, 16, 62, 240, 380, base + ID_LIST);

    st->keyEdit = MkEdit(ui, page, L"", 272, 62, 120, 24, base + ID_KEY);
    st->valEdit = MkEdit(ui, page, L"", 398, 62, 122, 24, base + ID_VAL);
    MkLabel(ui, page, L"Ký hiệu gõ → ký tự thay thế", 272, 92, 248, 18);
    MkButton(ui, page, L"Thêm / Cập nhật", 272, 114, 120, 28, base + ID_ADD, true);
    MkButton(ui, page, L"Xoá", 398, 114, 80, 28, base + ID_DEL);
    MkButton(ui, page, L"Khôi phục mặc định", 272, 150, 140, 26, base + ID_RESET);
    MkButton(ui, page, L"Nhập JSON...", 272, 182, 110, 26, base + ID_IMPORT);
    MkButton(ui, page, L"Xuất JSON...", 390, 182, 88, 26, base + ID_EXPORT);
    MkHint(ui, page, L"Ký tự đầu chuỗi phải là ký hiệu (không phải chữ/số). Tối đa 32 ký tự.", 272, 216, 248,
           40);

    SymbolsReload(st);

    ui.On(base + ID_SEARCH, [st]() { SymbolsReload(st); });

    ui.On(base + ID_LIST, [st]() {
        std::wstring k = SymbolSelectedKey(st);
        if (k.empty())
            return;
        SetEditText(st->keyEdit, k);
        auto it = st->s->Symbols.find(k);
        SetEditText(st->valEdit, it != st->s->Symbols.end() ? it->second : L"");
    });

    ui.On(base + ID_ADD, [st]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        std::wstring key = GetEditText(st->keyEdit), val = GetEditText(st->valEdit);
        while (!key.empty() && iswspace(key.back()))
            key.pop_back();
        size_t b = key.find_first_not_of(L" \t");
        if (b != std::wstring::npos)
            key = key.substr(b);
        if (key.empty() || key.size() > 32 || val.find_first_not_of(L" \t") == std::wstring::npos) {
            MessageBoxW(ui.window, L"Chuỗi ký hiệu hoặc ký tự thay thế không hợp lệ.", L"ICTC Key",
                        MB_ICONWARNING);
            return;
        }
        for (wchar_t c : key)
            if (c < 32 || c == 127) {
                MessageBoxW(ui.window, L"Chuỗi ký hiệu chứa ký tự điều khiển.", L"ICTC Key", MB_ICONWARNING);
                return;
            }
        s.Symbols[key] = val;
        ui.Save();
        SymbolsReload(st);
    });

    ui.On(base + ID_DEL, [st]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        std::wstring k = SymbolSelectedKey(st);
        if (k.empty())
            k = GetEditText(st->keyEdit);
        if (k.empty())
            return;
        s.Symbols.erase(k);
        ui.Save();
        SymbolsReload(st);
        SetEditText(st->keyEdit, L"");
        SetEditText(st->valEdit, L"");
    });

    ui.On(base + ID_RESET, [st]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        if (MessageBoxW(ui.window, L"Khôi phục danh sách ký hiệu về mặc định? Các ký hiệu tự thêm sẽ bị xoá.",
                        L"ICTC Key", MB_YESNO | MB_ICONQUESTION) == IDYES) {
            s.Symbols = DefaultSymbols();
            ui.Save();
            SymbolsReload(st);
        }
    });

    ui.On(base + ID_IMPORT, [st]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        wchar_t path[MAX_PATH] = L"";
        if (!OpenFileDlg(ui.window, path, MAX_PATH, false, L"JSON (*.json)\0*.json\0Tất cả\0*.*\0", L"json"))
            return;
        HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE)
            return;
        LARGE_INTEGER sz{};
        GetFileSizeEx(h, &sz);
        if (sz.QuadPart > 1024 * 1024) {
            CloseHandle(h);
            return;
        }
        std::string bytes((size_t)sz.QuadPart, 0);
        DWORD rd = 0;
        ReadFile(h, bytes.data(), (DWORD)bytes.size(), &rd, nullptr);
        CloseHandle(h);
        int wl = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), nullptr, 0);
        std::wstring text((size_t)wl, 0);
        MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), text.data(), wl);
        JsonValue root;
        int added = 0;
        if (JsonParse(text, root) && root.IsObject()) {
            for (auto& kv : root.object) {
                if (kv.second.type == JsonValue::String && !kv.first.empty() && kv.first.size() <= 32 &&
                    kv.second.string.size() <= 32) {
                    s.Symbols[kv.first] = kv.second.string;
                    added++;
                }
            }
        }
        if (added) {
            ui.Save();
            SymbolsReload(st);
        }
        wchar_t msg[128];
        swprintf(msg, 128, L"Đã nhập %d ký hiệu.", added);
        MessageBoxW(ui.window, msg, L"ICTC Key", MB_ICONINFORMATION);
    });

    ui.On(base + ID_EXPORT, [st]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        wchar_t path[MAX_PATH] = L"ky-hieu.json";
        if (!OpenFileDlg(ui.window, path, MAX_PATH, true, L"JSON (*.json)\0*.json\0", L"json"))
            return;
        JsonValue root;
        root.type = JsonValue::Object;
        for (auto& kv : s.Symbols) {
            JsonValue j;
            j.type = JsonValue::String;
            j.string = kv.second;
            root.object[kv.first] = j;
        }
        std::wstring json = JsonWrite(root, true);
        int len =
            WideCharToMultiByte(CP_UTF8, 0, json.c_str(), (int)json.size(), nullptr, 0, nullptr, nullptr);
        std::string bytes((size_t)len, 0);
        WideCharToMultiByte(CP_UTF8, 0, json.c_str(), (int)json.size(), bytes.data(), len, nullptr, nullptr);
        HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, 0, nullptr);
        if (h == INVALID_HANDLE_VALUE)
            return;
        DWORD wr = 0;
        WriteFile(h, bytes.data(), (DWORD)bytes.size(), &wr, nullptr);
        CloseHandle(h);
    });

    return page;
}

} // namespace ictckey
