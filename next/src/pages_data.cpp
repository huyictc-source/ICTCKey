#include "ui_internal.h"
#include "json.h"

#include <algorithm>
#include <windows.h>
#include <commdlg.h>
#include <tlhelp32.h>
#include <set>
#include <cstdio>
#include <cwctype>

namespace ictckey {

static std::wstring GetEditText(HWND h) {
    int n = GetWindowTextLengthW(h);
    std::wstring s((size_t)n, L'\0');
    GetWindowTextW(h, s.data(), n + 1);
    return s;
}
static void SetEditText(HWND h, const std::wstring& s) {
    SetWindowTextW(h, s.c_str());
}

static bool OpenFile(HWND owner, wchar_t* buf, size_t cch, bool save, const wchar_t* filter,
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

// ---------- Gõ tắt ----------

struct MacroPageState {
    HWND list = nullptr, keyEdit = nullptr, bodyEdit = nullptr;
    std::vector<std::wstring> ordered;
    Ui* ui = nullptr;
    InputSettings* s = nullptr;
};

static void MacroReload(MacroPageState* st) {
    InputSettings& s = *st->s;
    SendMessageW(st->list, LB_RESETCONTENT, 0, 0);
    st->ordered.clear();
    for (auto& kv : s.Macros)
        st->ordered.push_back(kv.first);
    std::sort(st->ordered.begin(), st->ordered.end());
    for (auto& k : st->ordered) {
        std::wstring shown = k + L"  →  " + s.Macros[k];
        if (shown.size() > 60)
            shown = shown.substr(0, 57) + L"...";
        SendMessageW(st->list, LB_ADDSTRING, 0, (LPARAM)shown.c_str());
    }
}

static std::wstring MacroSelectedKey(MacroPageState* st) {
    int sel = (int)SendMessageW(st->list, LB_GETCURSEL, 0, 0);
    return sel >= 0 && sel < (int)st->ordered.size() ? st->ordered[sel] : L"";
}

HWND BuildMacroPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_MACRO * 1000;
    const int ID_LIST = 1, ID_KEY = 2, ID_BODY = 3, ID_ADD = 4, ID_DEL = 5, ID_IMPORT = 6, ID_EXPORT = 7,
              ID_WR = 8, ID_WR_ADD = 9, ID_WR_DEL = 10, ID_WR_LIST = 11, ID_SEARCH = 12;

    auto* st = new MacroPageState();
    st->ui = &ui;
    st->s = &s;

    HWND search = MkEdit(ui, page, L"", 16, 12, 504, 24, base + ID_SEARCH);
    st->list = MkList(ui, page, 16, 42, 296, 210, base + ID_LIST);
    st->keyEdit = MkEdit(ui, page, L"", 328, 42, 192, 24, base + ID_KEY);
    MkLabel(ui, page, L"Nội dung (nhiều dòng được)", 328, 70, 192, 16);
    st->bodyEdit = MkEdit(ui, page, L"", 328, 88, 192, 120, base + ID_BODY, true);
    MkButton(ui, page, L"Thêm / Cập nhật", 328, 214, 96, 26, base + ID_ADD, true);
    MkButton(ui, page, L"Xoá", 432, 214, 88, 26, base + ID_DEL);
    MkButton(ui, page, L"Nhập...", 328, 246, 92, 24, base + ID_IMPORT);
    MkButton(ui, page, L"Xuất...", 428, 246, 92, 24, base + ID_EXPORT);
    MkHint(ui, page,
           L"Gõ mã + Space để mở rộng. Mã chỉ gồm chữ/số, tối đa 32 ký tự. Nhập hỗ trợ JSON và .txt (mã⇥nội "
           L"dung).",
           16, 258, 504, 30);

    MkHeader(ui, page, L"Từ điển cá nhân", 16, 296, 300, L"Rà soát sẽ bỏ qua các từ trong danh sách này");
    HWND wrEdit = MkEdit(ui, page, L"", 16, 352, 220, 24, base + ID_WR);
    MkButton(ui, page, L"Thêm từ", 244, 350, 80, 28, base + ID_WR_ADD, true);
    MkButton(ui, page, L"Xoá từ", 332, 350, 80, 28, base + ID_WR_DEL);
    HWND wrList = MkList(ui, page, 16, 382, 504, 96, base + ID_WR_LIST);

    auto wrReload = [&s, wrList]() {
        SendMessageW(wrList, LB_RESETCONTENT, 0, 0);
        for (auto& w : s.UserWords)
            SendMessageW(wrList, LB_ADDSTRING, 0, (LPARAM)w.c_str());
    };
    wrReload();
    ui.On(base + ID_WR_ADD, [&, wrEdit]() {
        std::wstring w = GetEditText(wrEdit);
        while (!w.empty() && iswspace(w.back()))
            w.pop_back();
        size_t b = w.find_first_not_of(L" \t");
        if (b != std::wstring::npos)
            w = w.substr(b);
        if (w.empty() || w.size() > 64 || s.UserWords.size() >= 5000)
            return;
        for (auto& e : s.UserWords)
            if (_wcsicmp(e.c_str(), w.c_str()) == 0) {
                SetEditText(wrEdit, L"");
                return;
            }
        s.UserWords.push_back(w);
        ui.Save();
        wrReload();
        SetEditText(wrEdit, L"");
    });
    ui.On(base + ID_WR_DEL, [&, wrList]() {
        int sel = (int)SendMessageW(wrList, LB_GETCURSEL, 0, 0);
        if (sel >= 0 && sel < (int)s.UserWords.size()) {
            s.UserWords.erase(s.UserWords.begin() + sel);
            ui.Save();
            wrReload();
        }
    });

    auto filterText = [search]() { return GetEditText(search); };

    auto reload = [st, filterText]() {
        InputSettings& s = *st->s;
        SendMessageW(st->list, LB_RESETCONTENT, 0, 0);
        st->ordered.clear();
        std::wstring f = filterText();
        std::transform(f.begin(), f.end(), f.begin(), ::towlower);
        for (auto& kv : s.Macros) {
            if (!f.empty() && SearchKey(kv.first).find(SearchKey(f)) == std::wstring::npos &&
                SearchKey(kv.second).find(SearchKey(f)) == std::wstring::npos)
                continue;
            st->ordered.push_back(kv.first);
        }
        std::sort(st->ordered.begin(), st->ordered.end());
        for (auto& k : st->ordered) {
            std::wstring shown = k + L"  →  " + s.Macros[k];
            if (shown.size() > 60)
                shown = shown.substr(0, 57) + L"...";
            SendMessageW(st->list, LB_ADDSTRING, 0, (LPARAM)shown.c_str());
        }
    };
    reload();

    ui.On(base + ID_SEARCH, [reload]() { reload(); });

    ui.On(base + ID_LIST, [st]() {
        std::wstring k = MacroSelectedKey(st);
        if (k.empty())
            return;
        SetEditText(st->keyEdit, k);
        auto it = st->s->Macros.find(k);
        SetEditText(st->bodyEdit, it != st->s->Macros.end() ? it->second : L"");
    });

    ui.On(base + ID_ADD, [st, reload]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        std::wstring key = GetEditText(st->keyEdit), body = GetEditText(st->bodyEdit);
        while (!key.empty() && iswspace(key.back()))
            key.pop_back();
        size_t b = key.find_first_not_of(L" \t");
        if (b != std::wstring::npos)
            key = key.substr(b);
        if (key.empty() || key.size() > 32 || body.find_first_not_of(L" \t\r\n") == std::wstring::npos) {
            MessageBoxW(ui.window, L"Mã không hợp lệ hoặc nội dung trống.", L"ICTC Key", MB_ICONWARNING);
            return;
        }
        for (wchar_t c : key)
            if (!iswalnum(c)) {
                MessageBoxW(ui.window, L"Mã chỉ được chứa chữ cái và chữ số.", L"ICTC Key", MB_ICONWARNING);
                return;
            }
        s.Macros[key] = body;
        ui.Save();
        reload();
    });

    ui.On(base + ID_DEL, [st, reload]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        std::wstring k = MacroSelectedKey(st);
        if (k.empty())
            k = GetEditText(st->keyEdit);
        if (k.empty())
            return;
        s.Macros.erase(k);
        ui.Save();
        reload();
        SetEditText(st->keyEdit, L"");
        SetEditText(st->bodyEdit, L"");
    });

    ui.On(base + ID_IMPORT, [st, reload]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        wchar_t path[MAX_PATH] = L"";
        if (!OpenFile(ui.window, path, MAX_PATH, false,
                      L"JSON (*.json)\0*.json\0Văn bản (*.txt)\0*.txt\0Tất cả\0*.*\0", L"json"))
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
        bool isTxt = wcsstr(path, L".txt") != nullptr;
        int added = 0;
        if (isTxt) {
            // Định dạng dòng: "mã<TAB>nội dung" hoặc "mã = nội dung".
            size_t pos = 0;
            while (pos <= text.size()) {
                size_t eol = text.find(L'\n', pos);
                if (eol == std::wstring::npos)
                    eol = text.size();
                std::wstring line = text.substr(pos, eol - pos);
                if (!line.empty() && line.back() == L'\r')
                    line.pop_back();
                pos = eol + 1;
                size_t sep = line.find(L'\t');
                if (sep == std::wstring::npos)
                    sep = line.find(L" = ");
                if (sep == std::wstring::npos)
                    continue;
                std::wstring k = line.substr(0, sep), v = line.substr(sep + (line[sep] == L'\t' ? 1 : 3));
                while (!k.empty() && iswspace(k.back()))
                    k.pop_back();
                size_t b = k.find_first_not_of(L" \t");
                if (b != std::wstring::npos)
                    k = k.substr(b);
                if (k.empty() || k.size() > 32 || v.find_first_not_of(L" \t\r\n") == std::wstring::npos)
                    continue;
                bool valid = true;
                for (wchar_t c : k)
                    if (!iswalnum(c)) {
                        valid = false;
                        break;
                    }
                if (valid) {
                    s.Macros[k] = v;
                    added++;
                }
            }
        } else {
            JsonValue root;
            if (JsonParse(text, root) && root.IsObject()) {
                for (auto& kv : root.object) {
                    if (kv.second.type == JsonValue::String && kv.first.size() <= 32 && !kv.first.empty()) {
                        bool valid = true;
                        for (wchar_t c : kv.first)
                            if (!iswalnum(c)) {
                                valid = false;
                                break;
                            }
                        if (valid) {
                            s.Macros[kv.first] = kv.second.string;
                            added++;
                        }
                    }
                }
            }
        }
        if (added) {
            ui.Save();
            reload();
        }
        wchar_t msg[128];
        swprintf(msg, 128, L"Đã nhập %d gõ tắt.", added);
        MessageBoxW(ui.window, msg, L"ICTC Key", MB_ICONINFORMATION);
    });

    ui.On(base + ID_EXPORT, [st]() {
        Ui& ui = *st->ui;
        InputSettings& s = *st->s;
        wchar_t path[MAX_PATH] = L"gotat.json";
        if (!OpenFile(ui.window, path, MAX_PATH, true, L"JSON (*.json)\0*.json\0", L"json"))
            return;
        JsonValue root;
        root.type = JsonValue::Object;
        for (auto& kv : s.Macros) {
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

// ---------- Ứng dụng ----------

HWND BuildAppsPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_APPS * 1000;
    const int ID_EXCL_EDIT = 1, ID_EXCL_ADD = 2, ID_EXCL_LIST = 3, ID_MODES_LIST = 5, ID_MODES_CLEAR = 6,
              ID_SMART = 7, ID_PROC = 8, ID_PROC_ADD = 9;

    int y = 16;
    MkHeader(ui, page, L"Loại trừ ứng dụng", 16, y, 560,
             L"Bộ gõ sẽ tắt ở các ứng dụng trong danh sách (game, phần mềm chống hook...)");
    y += 58;
    HWND exclEdit = MkEdit(ui, page, s.Excluded.c_str(), 16, y, 360, 60, base + ID_EXCL_EDIT, true);
    MkButton(ui, page, L"Thêm ứng dụng đang chạy", 16, y + 70, 180, 28, base + ID_EXCL_ADD);
    ui.On(base + ID_EXCL_ADD, [&, exclEdit]() {
        std::wstring cur = ui.ctx.hook ? ui.ctx.hook->CurrentApp() : L"";
        if (cur.empty()) {
            MessageBoxW(ui.window, L"Không xác định được ứng dụng.", L"ICTC Key", 0);
            return;
        }
        std::wstring cur2 = GetEditText(exclEdit);
        if (cur2.find(cur) == std::wstring::npos) {
            if (!cur2.empty() && cur2.back() != L',' && cur2.back() != L' ' && cur2.back() != L'\n')
                cur2 += L", ";
            cur2 += cur;
            SetEditText(exclEdit, cur2);
        }
    });
    ui.On(base + ID_EXCL_EDIT, [&, exclEdit]() {
        s.Excluded = GetEditText(exclEdit);
        ui.Save();
    });
    MkHint(ui, page, L"Phân cách bởi dấu phẩy: game.exe, notepad.exe", 200, y + 74, 320, 30);
    y += 102;

    MkLabel(ui, page, L"Ứng dụng đang chạy:", 16, y, 160, 20);
    HWND procCombo = MkCombo(ui, page, 16, y + 22, 320, 200, base + ID_PROC);
    {
        std::set<std::wstring> names;
        HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap != INVALID_HANDLE_VALUE) {
            PROCESSENTRY32W pe{};
            pe.dwSize = sizeof(pe);
            if (Process32FirstW(snap, &pe)) {
                do {
                    std::wstring n = pe.szExeFile;
                    if (n.size() > 4 && _wcsicmp(n.c_str() + n.size() - 4, L".exe") == 0)
                        n.resize(n.size() - 4);
                    names.insert(n);
                } while (Process32NextW(snap, &pe));
            }
            CloseHandle(snap);
        }
        for (auto& n : names)
            SendMessageW(procCombo, CB_ADDSTRING, 0, (LPARAM)n.c_str());
    }
    MkButton(ui, page, L"Thêm", 344, y + 21, 70, 26, base + ID_PROC_ADD);
    ui.On(base + ID_PROC_ADD, [&, procCombo, exclEdit]() {
        int sel = (int)SendMessageW(procCombo, CB_GETCURSEL, 0, 0);
        if (sel < 0)
            return;
        wchar_t buf[260]{};
        SendMessageW(procCombo, CB_GETLBTEXT, sel, (LPARAM)buf);
        std::wstring cur = GetEditText(exclEdit);
        if (cur.find(buf) == std::wstring::npos) {
            if (!cur.empty() && cur.back() != L',' && cur.back() != L' ' && cur.back() != L'\n')
                cur += L", ";
            cur += buf;
            SetEditText(exclEdit, cur);
        }
    });
    y += 52;

    MkCheck(ui, page, L"Ghi nhớ chế độ Việt/Anh theo từng ứng dụng", 16, y, 340, 22, base + ID_SMART,
            s.SmartSwitch);
    ui.On(base + ID_SMART, [&, page]() {
        s.SmartSwitch = SendMessageW(GetDlgItem(page, base + ID_SMART), BM_GETCHECK, 0, 0) == BST_CHECKED;
        ui.Save();
    });
    y += 30;
    MkLabel(ui, page, L"Đã ghi nhớ:", 16, y, 120, 20);
    MkButton(ui, page, L"Xoá tất cả", 420, y - 2, 100, 24, base + ID_MODES_CLEAR);
    y += 26;
    HWND modes = MkList(ui, page, 16, y, 504, 170, base + ID_MODES_LIST);

    auto fillModes = [&s, modes]() {
        SendMessageW(modes, LB_RESETCONTENT, 0, 0);
        for (auto& kv : s.AppModes) {
            std::wstring row = kv.first + L"  →  " + (kv.second ? L"Tiếng Việt" : L"Tiếng Anh");
            SendMessageW(modes, LB_ADDSTRING, 0, (LPARAM)row.c_str());
        }
    };
    fillModes();
    ui.On(base + ID_MODES_CLEAR, [&, modes, fillModes]() {
        s.AppModes.clear();
        ui.Save();
        fillModes();
    });

    return page;
}

} // namespace ictckey
