#include "ui_internal.h"
#include "convert.h"
#include "normalize.h"
#include "json.h"

#include <windows.h>
#include <commdlg.h>
#include <shellapi.h>
#include <algorithm>
#include <cstdio>
#include <cstring>
#include <cwctype>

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

static void CopyToClipboard(HWND owner, const std::wstring& text) {
    if (!OpenClipboard(owner))
        return;
    EmptyClipboard();
    size_t bytes = (text.size() + 1) * sizeof(wchar_t);
    HGLOBAL mem = GlobalAlloc(GMEM_MOVEABLE, bytes);
    if (mem) {
        void* p = GlobalLock(mem);
        memcpy(p, text.c_str(), bytes);
        GlobalUnlock(mem);
        SetClipboardData(CF_UNICODETEXT, mem);
    }
    CloseClipboard();
}

static bool PasteFromClipboard(HWND owner, std::wstring& out) {
    if (!OpenClipboard(owner))
        return false;
    HANDLE h = GetClipboardData(CF_UNICODETEXT);
    if (h) {
        const wchar_t* p = (const wchar_t*)GlobalLock(h);
        if (p) {
            out = p;
            GlobalUnlock(h);
            CloseClipboard();
            return true;
        }
        GlobalUnlock(h);
    }
    CloseClipboard();
    return false;
}

static void SetStatus(Ui& ui, const std::wstring& text) {
    SetWindowTextW(ui.statusBar, text.c_str());
}

// ---------- Chuyển mã ----------

HWND BuildConvertPage(Ui& ui) {
    HWND page = MkPage(ui);
    InputSettings& s = ui.ctx.settings;
    int base = PAGE_CONVERT * 1000;
    const int ID_MODE = 1, ID_SRC = 2, ID_DST = 3, ID_PASTE = 4, ID_RUN = 5, ID_COPY = 6, ID_CLIP = 7,
              ID_HIST = 8, ID_HISTCPY = 9, ID_HISTCLR = 10;

    MkLabel(ui, page, L"Chế độ:", 16, 16, 60, 20);
    HWND mode = MkCombo(ui, page, 80, 14, 320, 200, base + ID_MODE);
    for (int i = 0; i < 7; i++)
        SendMessageW(mode, CB_ADDSTRING, 0, (LPARAM)ConvertModeNames[i]);
    SendMessageW(mode, CB_SETCURSEL, s.ConvertMode, 0);
    ui.On(base + ID_MODE, [&, mode]() {
        int sel = (int)SendMessageW(mode, CB_GETCURSEL, 0, 0);
        s.ConvertMode = sel >= 0 ? sel : 0;
        ui.Save();
    });

    HWND src = MkEdit(ui, page, L"", 16, 44, 504, 130, base + ID_SRC, true);
    HWND dst = MkEdit(ui, page, L"", 16, 182, 504, 130, base + ID_DST, true, true);

    MkButton(ui, page, L"Dán từ clipboard", 16, 322, 118, 28, base + ID_PASTE);
    MkButton(ui, page, L"Chuyển", 142, 322, 96, 28, base + ID_RUN, true);
    MkButton(ui, page, L"Sao chép kết quả", 246, 322, 118, 28, base + ID_COPY);
    MkButton(ui, page, L"Chuyển clipboard", 372, 322, 140, 28, base + ID_CLIP);

    // Lịch sử chuyển đổi gần đây (tối đa 10, lưu trong settings).
    HWND hist = MkList(ui, page, 16, 382, 504, 74, base + ID_HIST);
    auto histReload = [&]() {
        SendMessageW(hist, LB_RESETCONTENT, 0, 0);
        for (auto& e : s.ClipHistory) {
            std::wstring line = e.second;
            std::wstring flat;
            for (wchar_t c : line)
                flat += (c == L'\r' || c == L'\n') ? L' ' : c;
            if (flat.size() > 90)
                flat = flat.substr(0, 90) + L"…";
            SendMessageW(hist, LB_ADDSTRING, 0, (LPARAM)flat.c_str());
        }
    };
    histReload();
    auto histAdd = [&](const std::wstring& in, const std::wstring& out) {
        if (out.empty())
            return;
        for (auto it = s.ClipHistory.begin(); it != s.ClipHistory.end(); ++it)
            if (it->second == out) {
                s.ClipHistory.erase(it);
                break;
            }
        s.ClipHistory.insert(s.ClipHistory.begin(), {in, out});
        if (s.ClipHistory.size() > 10)
            s.ClipHistory.resize(10);
        ui.Save();
        histReload();
    };
    auto histPick = [&]() {
        int sel = (int)SendMessageW(hist, LB_GETCURSEL, 0, 0);
        if (sel < 0 || sel >= (int)s.ClipHistory.size()) {
            SetStatus(ui, L"Chưa chọn mục lịch sử.");
            return;
        }
        CopyToClipboard(ui.window, s.ClipHistory[sel].second);
        SetEditText(dst, s.ClipHistory[sel].second);
        SetStatus(ui, L"Đã chép lại kết quả trong lịch sử.");
    };
    ui.On(base + ID_HISTCPY, histPick);
    ui.On(base + ID_HISTCLR, [&]() {
        s.ClipHistory.clear();
        ui.Save();
        histReload();
        SetStatus(ui, L"Đã xóa lịch sử chuyển đổi.");
    });
    MkLabel(ui, page, L"Kết quả gần đây:", 16, 356, 160, 20);
    MkButton(ui, page, L"Chép lại", 300, 354, 100, 26, base + ID_HISTCPY);
    MkButton(ui, page, L"Xóa lịch sử", 406, 354, 114, 26, base + ID_HISTCLR);

    auto run = [&, src, dst, mode]() {
        std::wstring text = GetEditText(src);
        int m = (int)SendMessageW(mode, CB_GETCURSEL, 0, 0);
        std::wstring out = TextConvert(text, m >= 0 ? m : 0);
        SetEditText(dst, out);
        histAdd(text, out);
    };
    ui.On(base + ID_RUN, run);
    ui.On(base + ID_PASTE, [&, src]() {
        std::wstring t;
        if (PasteFromClipboard(ui.window, t)) {
            SetEditText(src, t);
            SetStatus(ui, L"Đã dán từ clipboard.");
        } else
            SetStatus(ui, L"Clipboard không có văn bản.");
    });
    ui.On(base + ID_COPY, [&, dst]() {
        std::wstring t = GetEditText(dst);
        if (t.empty()) {
            SetStatus(ui, L"Chưa có kết quả.");
            return;
        }
        CopyToClipboard(ui.window, t);
        SetStatus(ui, L"Đã sao chép kết quả.");
    });
    ui.On(base + ID_CLIP, [&, mode]() {
        std::wstring t;
        if (PasteFromClipboard(ui.window, t)) {
            int m = (int)SendMessageW(mode, CB_GETCURSEL, 0, 0);
            std::wstring out = TextConvert(t, m >= 0 ? m : 0);
            CopyToClipboard(ui.window, out);
            histAdd(t, out);
            SetStatus(ui, L"Đã chuyển nội dung clipboard.");
        } else
            SetStatus(ui, L"Clipboard không có văn bản.");
    });
    return page;
}

// ---------- Mẫu văn bản ----------

struct SnippetPageState {
    Ui* ui;
    WorkspaceData* ws;
    HWND search, list, detail, linkList, linkUrl;
    std::vector<int> shownIdx;
};

static void SnippetsReload(SnippetPageState* st, const std::wstring& filter) {
    SendMessageW(st->list, LB_RESETCONTENT, 0, 0);
    st->shownIdx.clear();
    std::wstring key = SearchKey(filter);
    for (size_t i = 0; i < st->ws->Personal.Snippets.size(); i++) {
        auto& s = st->ws->Personal.Snippets[i];
        if (!key.empty()) {
            std::wstring hay = SearchKey(s.Title + L" " + s.Group + L" " + s.Alias + L" " + s.Body);
            if (hay.find(key) == std::wstring::npos)
                continue;
        }
        std::wstring row = s.Title;
        if (!s.Group.empty())
            row += L"  ·  " + s.Group;
        SendMessageW(st->list, LB_ADDSTRING, 0, (LPARAM)row.c_str());
        st->shownIdx.push_back((int)i);
    }
    SendMessageW(st->linkList, LB_RESETCONTENT, 0, 0);
    for (auto& l : st->ws->Personal.Links) {
        SendMessageW(st->linkList, LB_ADDSTRING, 0, (LPARAM)l.Name.c_str());
    }
}

static Snippet* SnippetsSelected(SnippetPageState* st) {
    int sel = (int)SendMessageW(st->list, LB_GETCURSEL, 0, 0);
    if (sel < 0 || sel >= (int)st->shownIdx.size())
        return nullptr;
    return &st->ws->Personal.Snippets[st->shownIdx[sel]];
}

// Dialog điền trường {{...}} — cửa sổ popup đơn giản, message loop riêng.
static void FillAndCopy(Ui& ui, const Snippet& snip) {
    auto fields = SnippetFields(snip.Body);
    if (fields.empty()) {
        CopyToClipboard(ui.window, RenderSnippet(snip.Body, {}));
        SetStatus(ui, L"Đã sao chép mẫu — dán bằng Ctrl+V.");
        return;
    }
    struct Field {
        HWND edit;
        std::wstring name;
    };
    std::vector<Field> edits;
    int dlgH = 70 + (int)fields.size() * 48;
    HWND dlg = CreateWindowExW(WS_EX_DLGMODALFRAME | WS_EX_TOPMOST, L"ICTCKeyPage",
                               (L"Điền trường — " + snip.Title).c_str(), WS_POPUP | WS_CAPTION | WS_SYSMENU,
                               CW_USEDEFAULT, CW_USEDEFAULT, 420, dlgH, ui.window, nullptr,
                               GetModuleHandleW(nullptr), nullptr);
    int y = 16;
    for (auto& f : fields) {
        HWND label = CreateWindowExW(0, L"STATIC", f.c_str(), WS_CHILD | WS_VISIBLE, 12, y, 380, 18, dlg,
                                     nullptr, GetModuleHandleW(nullptr), nullptr);
        (void)label;
        HWND edit = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"", WS_CHILD | WS_VISIBLE | ES_AUTOHSCROLL,
                                    12, y + 20, 380, 22, dlg, (HMENU)(INT_PTR)(200 + edits.size()),
                                    GetModuleHandleW(nullptr), nullptr);
        edits.push_back({edit, f});
        y += 46;
    }
    HWND ok = CreateWindowExW(0, L"BUTTON", L"Chép", BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE, 220, y + 8, 90,
                              30, dlg, (HMENU)IDOK, GetModuleHandleW(nullptr), nullptr);
    HWND cancel = CreateWindowExW(0, L"BUTTON", L"Huỷ", BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE, 320, y + 8, 80,
                                  30, dlg, (HMENU)IDCANCEL, GetModuleHandleW(nullptr), nullptr);
    (void)ok;
    (void)cancel;
    ShowWindow(dlg, SW_SHOW);
    MSG m;
    bool done = false, accepted = false;
    while (!done && GetMessageW(&m, nullptr, 0, 0)) {
        // Chỉ xử lý message của dlg hoặc thread
        if (m.message == WM_COMMAND && (HWND)m.hwnd == dlg) {
            if (LOWORD(m.wParam) == IDOK) {
                accepted = true;
                done = true;
            }
            if (LOWORD(m.wParam) == IDCANCEL)
                done = true;
        }
        if (m.message == WM_CLOSE && (HWND)m.hwnd == dlg)
            done = true;
        TranslateMessage(&m);
        DispatchMessageW(&m);
    }
    if (accepted) {
        std::vector<std::pair<std::wstring, std::wstring>> values;
        for (auto& f : edits)
            values.push_back({f.name, GetEditText(f.edit)});
        CopyToClipboard(ui.window, RenderSnippet(snip.Body, values));
        SetStatus(ui, L"Đã chép mẫu đã điền trường.");
    }
    DestroyWindow(dlg);
}

HWND BuildSnippetsPage(Ui& ui) {
    HWND page = MkPage(ui);
    int base = PAGE_SNIPPETS * 1000;
    const int ID_SEARCH = 1, ID_LIST = 2, ID_COPY = 3, ID_FILL = 4, ID_ADD = 5, ID_DEL = 6, ID_IMPORT = 7,
              ID_EXPORT = 8, ID_LINKS = 9, ID_LINKURL = 10, ID_LINKADD = 11;

    auto* st = new SnippetPageState();
    st->ui = &ui;
    st->ws = GetWorkspace();
    MkLabel(ui, page, L"Tìm mẫu:", 16, 12, 100, 18);
    st->search = MkEdit(ui, page, L"", 120, 10, 400, 24, base + ID_SEARCH);
    st->list = MkList(ui, page, 16, 40, 250, 210, base + ID_LIST);
    MkButton(ui, page, L"Sao chép mẫu", 16, 258, 120, 28, base + ID_COPY, true);
    MkButton(ui, page, L"Điền trường & chép", 144, 258, 140, 28, base + ID_FILL);
    MkButton(ui, page, L"Thêm mẫu", 292, 258, 90, 28, base + ID_ADD);
    MkButton(ui, page, L"Xoá mẫu", 16, 292, 90, 28, base + ID_DEL);
    MkButton(ui, page, L"Nhập JSON...", 114, 292, 110, 28, base + ID_IMPORT);
    MkButton(ui, page, L"Xuất JSON...", 232, 292, 110, 28, base + ID_EXPORT);

    st->detail = MkEdit(ui, page, L"", 284, 40, 236, 210, base + 20, true, true);
    MkLabel(ui, page, L"Liên kết ICTC:", 284, 258, 200, 20);
    st->linkList = MkList(ui, page, 284, 280, 236, 140, base + ID_LINKS);
    st->linkUrl = MkEdit(ui, page, L"", 284, 426, 160, 24, base + ID_LINKURL);
    MkButton(ui, page, L"Thêm", 452, 424, 68, 28, base + ID_LINKADD);

    SnippetsReload(st, L"");

    ui.On(base + ID_SEARCH, [st]() { SnippetsReload(st, GetEditText(st->search)); });
    ui.On(base + ID_LIST, [st]() {
        Snippet* s = SnippetsSelected(st);
        if (s)
            SetEditText(st->detail, s->Title + L"\r\n\r\n" + s->Body);
    });
    ui.On(base + ID_COPY, [st]() {
        Snippet* s = SnippetsSelected(st);
        if (!s) {
            SetStatus(*st->ui, L"Chưa chọn mẫu.");
            return;
        }
        CopyToClipboard(st->ui->window, RenderSnippet(s->Body, {}));
        SetStatus(*st->ui, L"Đã sao chép mẫu — dán bằng Ctrl+V.");
    });
    ui.On(base + ID_FILL, [st]() {
        Snippet* s = SnippetsSelected(st);
        if (!s) {
            SetStatus(*st->ui, L"Chưa chọn mẫu.");
            return;
        }
        FillAndCopy(*st->ui, *s);
    });
    ui.On(base + ID_ADD, [st]() {
        Ui& ui = *st->ui;
        Snippet s;
        s.Id = std::to_wstring(GetTickCount64());
        s.Title = L"Mẫu mới";
        s.Group = L"Cá nhân";
        s.Body = L"Nội dung mẫu...";
        st->ws->Personal.Snippets.push_back(s);
        SaveWorkspaceFile();
        SetEditText(st->search, L"");
        SnippetsReload(st, L"");
        int idx = (int)SendMessageW(st->list, LB_GETCOUNT, 0, 0) - 1;
        SendMessageW(st->list, LB_SETCURSEL, idx, 0);
        Snippet* ns = &st->ws->Personal.Snippets.back();
        SetEditText(st->detail, ns->Title + L"\r\n\r\n" + ns->Body);
        SetStatus(ui, L"Đã thêm mẫu — nội dung mẫu đơn giản, sửa trong workspace.json.");
    });
    ui.On(base + ID_DEL, [st]() {
        Ui& ui = *st->ui;
        Snippet* s = SnippetsSelected(st);
        if (!s)
            return;
        auto& vec = st->ws->Personal.Snippets;
        for (size_t i = 0; i < vec.size(); i++) {
            if (&vec[i] == s) {
                vec.erase(vec.begin() + i);
                break;
            }
        }
        SaveWorkspaceFile();
        SnippetsReload(st, GetEditText(st->search));
        SetStatus(ui, L"Đã xoá mẫu.");
    });
    ui.On(base + ID_IMPORT, [st]() {
        Ui& ui = *st->ui;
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
        Catalog c;
        std::wstring err;
        if (LoadCatalogJson(path, c, err)) {
            for (auto& s : c.Snippets)
                st->ws->Personal.Snippets.push_back(s);
            for (auto& l : c.Links)
                st->ws->Personal.Links.push_back(l);
            SaveWorkspaceFile();
            SnippetsReload(st, L"");
            SetStatus(ui, L"Đã nhập danh mục.");
        } else {
            MessageBoxW(ui.window, err.c_str(), L"ICTC Key", MB_ICONWARNING);
        }
    });
    ui.On(base + ID_EXPORT, [st]() {
        Ui& ui = *st->ui;
        Catalog c = st->ws->Personal;
        wchar_t path[MAX_PATH] = L"danh-muc.json";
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
        if (SaveCatalogJson(path, c))
            SetStatus(ui, L"Đã xuất danh mục.");
        else
            MessageBoxW(ui.window, L"Không ghi được tệp.", L"ICTC Key", MB_ICONWARNING);
    });
    ui.On(base + ID_LINKADD, [st]() {
        Ui& ui = *st->ui;
        std::wstring url = GetEditText(st->linkUrl);
        if (url.size() < 8 || url.compare(0, 8, L"https://") != 0) {
            MessageBoxW(ui.window, L"Liên kết phải là địa chỉ HTTPS.", L"ICTC Key", MB_ICONWARNING);
            return;
        }
        Shortcut l;
        l.Url = url;
        l.Name = url.size() > 60 ? url.substr(0, 57) + L"..." : url;
        st->ws->Personal.Links.push_back(l);
        SaveWorkspaceFile();
        SendMessageW(st->linkList, LB_ADDSTRING, 0, (LPARAM)l.Name.c_str());
        SetEditText(st->linkUrl, L"");
    });
    ui.On(base + ID_LINKS, [st]() {
        Ui& ui = *st->ui;
        int sel = (int)SendMessageW(st->linkList, LB_GETCURSEL, 0, 0);
        if (sel >= 0 && sel < (int)st->ws->Personal.Links.size()) {
            ShellExecuteW(ui.window, L"open", st->ws->Personal.Links[sel].Url.c_str(), nullptr, nullptr,
                          SW_SHOWNORMAL);
        }
    });

    return page;
}

// ---------- Rà soát ----------

struct ReviewPageState {
    std::vector<Suggestion> current;
    std::wstring currentText;
};

HWND BuildReviewPage(Ui& ui) {
    HWND page = MkPage(ui);
    int base = PAGE_REVIEW * 1000;
    const int ID_SRC = 1, ID_RUN = 2, ID_LIST = 3, ID_APPLY = 4, ID_COPY = 5, ID_PASTE = 6, ID_ADDWORD = 7,
              ID_EXPORT = 8, ID_APPLYALL = 9;

    auto* st = new ReviewPageState();
    HWND src = MkEdit(ui, page, L"", 16, 14, 504, 110, base + ID_SRC, true);
    HWND list = MkList(ui, page, 16, 132, 504, 150, base + ID_LIST);
    MkButton(ui, page, L"Kiểm tra", 16, 290, 100, 28, base + ID_RUN, true);
    MkButton(ui, page, L"Áp dụng gợi ý", 124, 290, 140, 28, base + ID_APPLY);
    MkButton(ui, page, L"Áp dụng tất cả", 272, 290, 140, 28, base + ID_APPLYALL);
    MkButton(ui, page, L"Thêm từ vào từ điển", 420, 290, 160, 28, base + ID_ADDWORD);
    MkButton(ui, page, L"Xuất báo cáo...", 420, 326, 120, 28, base + ID_EXPORT);
    MkButton(ui, page, L"Sao chép văn bản", 16, 326, 130, 28, base + ID_COPY);
    MkButton(ui, page, L"Dán từ clipboard", 154, 326, 130, 28, base + ID_PASTE);
    MkLabel(ui, page, L"Dán văn bản cần rà soát, bấm Kiểm tra rồi chọn gợi ý để áp dụng.", 16, 366, 504, 20);

    auto run = [st, src, list, &ui]() {
        st->currentText = GetEditText(src);
        st->current = ReviewText(st->currentText);
        SendMessageW(list, LB_RESETCONTENT, 0, 0);
        for (auto& s : st->current) {
            std::wstring row =
                L"[" + s.group + L"] " +
                (s.original.empty() ? L"(khoảng trắng) → bỏ" : s.original + L"  →  " + s.replacement);
            SendMessageW(list, LB_ADDSTRING, 0, (LPARAM)row.c_str());
        }
        SetStatus(ui, st->current.empty() ? L"Không tìm thấy vấn đề."
                                          : (std::to_wstring(st->current.size()) + L" gợi ý.").c_str());
    };
    ui.On(base + ID_RUN, run);
    ui.On(base + ID_PASTE, [&, src]() {
        std::wstring t;
        if (PasteFromClipboard(ui.window, t))
            SetEditText(src, t);
    });
    ui.On(base + ID_COPY, [&, src]() {
        CopyToClipboard(ui.window, GetEditText(src));
        SetStatus(ui, L"Đã sao chép văn bản.");
    });
    ui.On(base + ID_APPLY, [&, src, list, st, run]() {
        int sel = (int)SendMessageW(list, LB_GETCURSEL, 0, 0);
        if (sel < 0 || sel >= (int)st->current.size()) {
            SetStatus(ui, L"Chưa chọn gợi ý.");
            return;
        }
        auto& sg = st->current[sel];
        st->currentText = st->currentText.substr(0, sg.start) + sg.replacement +
                          st->currentText.substr(sg.start + sg.original.size());
        SetEditText(src, st->currentText);
        run();
    });
    // Áp dụng tất cả gợi ý: áp dụng ngược từ cuối để không lệch offset
    ui.On(base + ID_APPLYALL, [&, src, list, st, run]() {
        if (st->current.empty()) {
            SetStatus(ui, L"Không có gợi ý nào.");
            return;
        }
        std::wstring text = GetEditText(src);
        // Áp dụng từ cuối về đầu để offset không bị dịch
        auto sorted = st->current;
        std::sort(sorted.begin(), sorted.end(),
                  [](const Suggestion& a, const Suggestion& b) { return a.start > b.start; });
        int applied = 0;
        for (auto& sg : sorted) {
            if (sg.start + (int)sg.original.size() <= (int)text.size()) {
                text = text.substr(0, sg.start) + sg.replacement + text.substr(sg.start + sg.original.size());
                applied++;
            }
        }
        SetEditText(src, text);
        st->currentText = text;
        run();
        SetStatus(ui, (std::to_wstring(applied) + L" gợi ý đã được áp dụng.").c_str());
    });
    ui.On(base + ID_ADDWORD, [&, list, st]() {
        int sel = (int)SendMessageW(list, LB_GETCURSEL, 0, 0);
        if (sel < 0 || sel >= (int)st->current.size()) {
            SetStatus(ui, L"Chưa chọn gợi ý.");
            return;
        }
        std::wstring w = st->current[sel].original;
        if (w.empty())
            w = st->current[sel].replacement;
        while (!w.empty() && iswspace(w.back()))
            w.pop_back();
        size_t b = w.find_first_not_of(L" \t");
        if (b != std::wstring::npos)
            w = w.substr(b);
        if (w.empty() || w.size() > 64) {
            SetStatus(ui, L"Không có từ hợp lệ để thêm.");
            return;
        }
        auto& words = ui.ctx.settings.UserWords;
        for (auto& e : words)
            if (_wcsicmp(e.c_str(), w.c_str()) == 0) {
                SetStatus(ui, L"Từ đã có trong từ điển.");
                return;
            }
        words.push_back(w);
        ui.Save();
        SetProofreaderUserWords(words);
        SetStatus(ui, (L"Đã thêm \"" + w + L"\" vào từ điển cá nhân.").c_str());
    });
    // Export báo cáo ra file TXT/CSV
    ui.On(base + ID_EXPORT, [&, st]() {
        if (st->current.empty()) {
            SetStatus(ui, L"Chưa có gợi ý. Bấm Kiểm tra trước.");
            return;
        }
        wchar_t path[MAX_PATH] = L"bao-cao-ra-soat.txt";
        OPENFILENAMEW ofn{};
        ofn.lStructSize = sizeof(ofn);
        ofn.hwndOwner = ui.window;
        ofn.lpstrFile = path;
        ofn.nMaxFile = MAX_PATH;
        ofn.lpstrFilter = L"Văn bản (*.txt)\0*.txt\0CSV (*.csv)\0*.csv\0";
        ofn.lpstrDefExt = L"txt";
        ofn.Flags = OFN_OVERWRITEPROMPT;
        if (!GetSaveFileNameW(&ofn))
            return;
        bool csv = path[wcslen(path) - 1] == L'v'; // .csv
        FILE* f = _wfopen(path, L"w, ccs=UTF-8");
        if (!f) {
            MessageBoxW(ui.window, L"Không ghi được tệp.", L"ICTC Key", MB_ICONWARNING);
            return;
        }
        if (csv)
            fwprintf(f, L"STT,Nhóm,Gốc,Thay thế,Lý do\n");
        else
            fwprintf(f, L"BÁO CÁO RÀ SOÁT VĂN BẢN\n%s\nTổng: %zu gợi ý\n\n",
                     st->currentText.empty() ? L"" : st->currentText.substr(0, 60).c_str(),
                     st->current.size());
        int n = 1;
        for (auto& s : st->current) {
            if (csv)
                fwprintf(f, L"%d,%s,%s,%s,%s\n", n++, s.group.c_str(), s.original.c_str(),
                         s.replacement.c_str(), s.reason.c_str());
            else
                fwprintf(f, L"%d. [%s] \"%s\"  →  \"%s\"\n   %s\n\n", n++, s.group.c_str(),
                         s.original.c_str(), s.replacement.c_str(), s.reason.c_str());
        }
        fclose(f);
        SetStatus(
            ui,
            (std::wstring(L"Đã xuất ") + std::to_wstring(st->current.size()) + L" gợi ý ra tệp.").c_str());
    });
    return page;
}

} // namespace ictckey
