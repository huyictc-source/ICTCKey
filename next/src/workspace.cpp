#include "workspace.h"
#include "json.h"
#include "normalize.h"

#include <windows.h>
#include <wininet.h>
#include <cwctype>
#include <cstdio>
#include <cstdint>
#include <algorithm>

namespace ictckey {

std::wstring WorkspaceDir() {
    wchar_t buf[MAX_PATH];
    DWORD n = GetEnvironmentVariableW(L"LOCALAPPDATA", buf, MAX_PATH);
    std::wstring base =
        (n > 0 && n < MAX_PATH) ? std::wstring(buf, n) : std::wstring(L"C:\\Users\\Public\\AppData\\Local");
    return base + L"\\ICTC\\ICTCKey";
}

static std::wstring WorkspacePath() {
    return WorkspaceDir() + L"\\workspace.json";
}

static bool WriteUtf8File(const std::wstring& path, const std::wstring& text) {
    int len = WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), nullptr, 0, nullptr, nullptr);
    std::string bytes((size_t)len, '\0');
    WideCharToMultiByte(CP_UTF8, 0, text.c_str(), (int)text.size(), bytes.data(), len, nullptr, nullptr);
    HANDLE h =
        CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
        return false;
    DWORD wr = 0;
    BOOL ok = bytes.empty() || WriteFile(h, bytes.data(), (DWORD)bytes.size(), &wr, nullptr);
    CloseHandle(h);
    return ok != 0;
}

static std::wstring ReadUtf8File(const std::wstring& path, size_t limit) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE)
        return L"";
    LARGE_INTEGER sz{};
    if (!GetFileSizeEx(h, &sz) || sz.QuadPart < 0 || (uint64_t)sz.QuadPart > limit) {
        CloseHandle(h);
        return L"";
    }
    std::string bytes((size_t)sz.QuadPart, '\0');
    DWORD rd = 0;
    BOOL ok = bytes.empty() || ReadFile(h, bytes.data(), (DWORD)bytes.size(), &rd, nullptr);
    CloseHandle(h);
    if (!ok)
        return L"";
    int wl = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), nullptr, 0);
    if (wl <= 0)
        return L"";
    std::wstring out((size_t)wl, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), out.data(), wl);
    // Bỏ BOM.
    if (!out.empty() && out[0] == 0xFEFF)
        out.erase(out.begin());
    return out;
}

static std::wstring JsonStr(const JsonValue* v) {
    return v && v->type == JsonValue::String ? v->string : L"";
}

static void ParseSnippets(const JsonValue* arr, std::vector<Snippet>& out) {
    if (!arr || arr->type != JsonValue::Array)
        return;
    for (const auto& item : arr->array) {
        if (item.type != JsonValue::Object)
            continue;
        Snippet s;
        s.Id = JsonStr(item.Find(L"Id"));
        s.Title = JsonStr(item.Find(L"Title"));
        s.Group = JsonStr(item.Find(L"Group"));
        s.Alias = JsonStr(item.Find(L"Alias"));
        s.Body = JsonStr(item.Find(L"Body"));
        if (s.Id.empty()) {
            // sinh id đơn giản
            s.Id = std::to_wstring(GetTickCount64()) + L"-" + std::to_wstring(out.size());
        }
        out.push_back(std::move(s));
    }
}
static void ParseLinks(const JsonValue* arr, std::vector<Shortcut>& out) {
    if (!arr || arr->type != JsonValue::Array)
        return;
    for (const auto& item : arr->array) {
        if (item.type != JsonValue::Object)
            continue;
        Shortcut l;
        l.Name = JsonStr(item.Find(L"Name"));
        l.Url = JsonStr(item.Find(L"Url"));
        out.push_back(std::move(l));
    }
}

static JsonValue ToJson(const Catalog& c) {
    JsonValue root;
    root.type = JsonValue::Object;
    JsonValue ver;
    ver.type = JsonValue::Number;
    ver.number = c.Version;
    root.object[L"Version"] = ver;
    JsonValue snips;
    snips.type = JsonValue::Array;
    for (auto& s : c.Snippets) {
        JsonValue o;
        o.type = JsonValue::Object;
        auto put = [&](const wchar_t* k, const std::wstring& v) {
            JsonValue j;
            j.type = JsonValue::String;
            j.string = v;
            o.object[k] = j;
        };
        put(L"Id", s.Id);
        put(L"Title", s.Title);
        put(L"Group", s.Group);
        put(L"Alias", s.Alias);
        put(L"Body", s.Body);
        snips.array.push_back(o);
    }
    JsonValue links;
    links.type = JsonValue::Array;
    for (auto& l : c.Links) {
        JsonValue o;
        o.type = JsonValue::Object;
        JsonValue n;
        n.type = JsonValue::String;
        n.string = l.Name;
        o.object[L"Name"] = n;
        JsonValue u;
        u.type = JsonValue::String;
        u.string = l.Url;
        o.object[L"Url"] = u;
        links.array.push_back(o);
    }
    root.object[L"Snippets"] = snips;
    root.object[L"Links"] = links;
    return root;
}

static WorkspaceData* g_workspace = nullptr;

WorkspaceData* GetWorkspace() {
    if (g_workspace)
        return g_workspace;
    g_workspace = new WorkspaceData();
    std::wstring text = ReadUtf8File(WorkspacePath(), 4 * 1024 * 1024);
    if (text.empty()) {
        // Mặc định 2 mẫu như bản C#.
        Catalog& p = g_workspace->Personal;
        p.Snippets.push_back({L"moi-hop-1", L"Mời họp", L"Văn phòng", L"moi-hop",
                              L"Kính mời {{người nhận}} tham dự cuộc họp về {{nội dung}} vào {{thời gian}}, "
                              L"tại {{địa điểm}}.\n\nTrân trọng."});
        p.Snippets.push_back({L"nhan-ho-so-1", L"Xác nhận đã nhận hồ sơ", L"Văn phòng", L"nhan-ho-so",
                              L"Đã tiếp nhận hồ sơ {{tên hồ sơ}} của {{đơn vị}}. Chúng tôi sẽ phản hồi sau "
                              L"khi rà soát.\n\nTrân trọng."});
        return g_workspace;
    }
    JsonValue root;
    if (!JsonParse(text, root) || root.type != JsonValue::Object)
        return g_workspace;
    g_workspace->Version = (int)(root.Find(L"Version") && root.Find(L"Version")->type == JsonValue::Number
                                     ? root.Find(L"Version")->number
                                     : 1);
    if (const JsonValue* p = root.Find(L"Personal")) {
        if (p->IsObject()) {
            ParseSnippets(p->Find(L"Snippets"), g_workspace->Personal.Snippets);
            ParseLinks(p->Find(L"Links"), g_workspace->Personal.Links);
        }
    }
    if (const JsonValue* s = root.Find(L"Shared")) {
        if (s->IsObject()) {
            ParseSnippets(s->Find(L"Snippets"), g_workspace->Shared.Snippets);
            ParseLinks(s->Find(L"Links"), g_workspace->Shared.Links);
        }
    }
    g_workspace->SharedSource = JsonStr(root.Find(L"SharedSource"));
    return g_workspace;
}

void SaveWorkspaceFile() {
    WorkspaceData* w = GetWorkspace();
    if (!w)
        return;
    JsonValue root;
    root.type = JsonValue::Object;
    JsonValue ver;
    ver.type = JsonValue::Number;
    ver.number = w->Version;
    root.object[L"Version"] = ver;
    // Personal / Shared là Catalog → tái dùng ToJson nhưng cần lồng object.
    auto catalogObj = [](const Catalog& c) {
        JsonValue j = ToJson(c);
        return j;
    };
    root.object[L"Personal"] = catalogObj(w->Personal);
    root.object[L"Shared"] = catalogObj(w->Shared);
    JsonValue src;
    src.type = JsonValue::String;
    src.string = w->SharedSource;
    root.object[L"SharedSource"] = src;
    std::wstring dir = WorkspaceDir();
    CreateDirectoryW(dir.substr(0, dir.find_last_of(L"\\/")).c_str(), nullptr);
    CreateDirectoryW(dir.c_str(), nullptr);
    WriteUtf8File(WorkspacePath(), JsonWrite(root, true));
}

bool ParseCatalog(const std::wstring& json, Catalog& out, std::wstring& error) {
    JsonValue root;
    if (!JsonParse(json, root) || root.type != JsonValue::Object) {
        error = L"JSON không hợp lệ.";
        return false;
    }
    Catalog c;
    c.Version = (int)(root.Find(L"Version") && root.Find(L"Version")->type == JsonValue::Number
                          ? root.Find(L"Version")->number
                          : 1);
    ParseSnippets(root.Find(L"Snippets"), c.Snippets);
    ParseLinks(root.Find(L"Links"), c.Links);
    if (c.Snippets.size() > 500 || c.Links.size() > 100) {
        error = L"Danh mục vượt giới hạn (500 mẫu, 100 liên kết).";
        return false;
    }
    out = std::move(c);
    return true;
}

bool SaveCatalogJson(const std::wstring& path, const Catalog& catalog) {
    return WriteUtf8File(path, JsonWrite(ToJson(catalog), true));
}

bool LoadCatalogJson(const std::wstring& path, Catalog& out, std::wstring& error) {
    std::wstring text = ReadUtf8File(path, 2 * 1024 * 1024);
    if (text.empty()) {
        error = L"Không đọc được tệp.";
        return false;
    }
    return ParseCatalog(text, out, error);
}

std::wstring SearchKey(const std::wstring& text) {
    // Bỏ dấu + chữ thường, đ→d.
    std::wstring lower = ToLowerVi(ToNfd(text));
    std::wstring out;
    for (wchar_t c : lower) {
        if (c >= 0x0300 && c <= 0x036F)
            continue;
        out += (c == L'đ') ? L'd' : c;
    }
    return out;
}

std::vector<std::wstring> SnippetFields(const std::wstring& body) {
    std::vector<std::wstring> fields;
    size_t pos = 0;
    while ((pos = body.find(L"{{", pos)) != std::wstring::npos) {
        size_t end = body.find(L"}}", pos + 2);
        if (end == std::wstring::npos)
            break;
        std::wstring name = body.substr(pos + 2, end - pos - 2);
        // trim
        size_t b = name.find_first_not_of(L" \t\r\n"), e = name.find_last_not_of(L" \t\r\n");
        if (b != std::wstring::npos && name.size() - b <= 72) {
            std::wstring key = name.substr(b, e - b + 1);
            bool dup = false;
            for (auto& f : fields)
                if (f == key) {
                    dup = true;
                    break;
                }
            if (!dup)
                fields.push_back(key);
        }
        pos = end + 2;
    }
    return fields;
}

std::wstring RenderSnippet(const std::wstring& body,
                           const std::vector<std::pair<std::wstring, std::wstring>>& values) {
    std::wstring out = body;
    size_t pos = 0;
    while ((pos = out.find(L"{{", pos)) != std::wstring::npos) {
        size_t end = out.find(L"}}", pos + 2);
        if (end == std::wstring::npos)
            break;
        std::wstring name = out.substr(pos + 2, end - pos - 2);
        size_t b = name.find_first_not_of(L" \t\r\n"), e = name.find_last_not_of(L" \t\r\n");
        if (b == std::wstring::npos) {
            pos = end + 2;
            continue;
        }
        name = name.substr(b, e - b + 1);
        bool replaced = false;
        for (auto& kv : values) {
            if (kv.first == name) {
                out.replace(pos, end + 2 - pos, kv.second);
                pos += kv.second.size();
                replaced = true;
                break;
            }
        }
        if (!replaced)
            pos = end + 2;
    }
    return ToNfc(out);
}

bool FetchCatalog(const std::wstring& url, Catalog& out, std::wstring& error) {
    // Chỉ chấp nhận HTTPS.
    if (url.size() < 8 || url.compare(0, 8, L"https://") != 0) {
        error = L"Chỉ chấp nhận địa chỉ HTTPS.";
        return false;
    }
    std::wstring wurl = url;
    int len = WideCharToMultiByte(CP_UTF8, 0, wurl.c_str(), (int)wurl.size(), nullptr, 0, nullptr, nullptr);
    std::string aurl((size_t)len, '\0');
    WideCharToMultiByte(CP_UTF8, 0, wurl.c_str(), (int)wurl.size(), aurl.data(), len, nullptr, nullptr);

    HINTERNET inet = InternetOpenW(L"ICTCKey/1.0", INTERNET_OPEN_TYPE_PRECONFIG, nullptr, nullptr, 0);
    if (!inet) {
        error = L"Không khởi tạo được WinINet.";
        return false;
    }
    HINTERNET conn = InternetOpenUrlA(inet, aurl.c_str(), nullptr, 0,
                                      INTERNET_FLAG_RELOAD | INTERNET_FLAG_NO_CACHE_WRITE |
                                          INTERNET_FLAG_SECURE | INTERNET_FLAG_NO_AUTO_REDIRECT,
                                      0);
    if (!conn) {
        error = L"Không tải được danh mục (kiểm tra địa chỉ/kết nối).";
        InternetCloseHandle(inet);
        return false;
    }
    // Kiểm tra HTTP 200.
    DWORD status = 0, sz = sizeof(status);
    if (!HttpQueryInfoA(conn, HTTP_QUERY_STATUS_CODE | HTTP_QUERY_FLAG_NUMBER, &status, &sz, nullptr) ||
        status != 200) {
        error = L"Máy chủ không trả HTTP 200.";
        InternetCloseHandle(conn);
        InternetCloseHandle(inet);
        return false;
    }
    std::string bytes;
    char buf[8192];
    DWORD rd = 0;
    while (InternetReadFile(conn, buf, sizeof(buf), &rd) && rd > 0) {
        bytes.append(buf, rd);
        if (bytes.size() > 1024 * 1024)
            break;
    }
    InternetCloseHandle(conn);
    InternetCloseHandle(inet);
    if (bytes.size() > 1024 * 1024) {
        error = L"Danh mục vượt 1 MB.";
        return false;
    }
    int wl = MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), nullptr, 0);
    std::wstring text((size_t)wl, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, bytes.data(), (int)bytes.size(), text.data(), wl);
    return ParseCatalog(text, out, error);
}

} // namespace ictckey
