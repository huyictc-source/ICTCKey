#pragma once
#include <string>
#include <vector>

namespace ictckey {

struct Snippet {
    std::wstring Id, Title, Group, Alias, Body;
};
struct Shortcut {
    std::wstring Name, Url;
};
struct Catalog {
    int Version = 1;
    std::vector<Snippet> Snippets;
    std::vector<Shortcut> Links;
};
struct WorkspaceData {
    int Version = 1;
    Catalog Personal;
    Catalog Shared;
    std::wstring SharedSource;
};

WorkspaceData* GetWorkspace();
void SaveWorkspaceFile();
std::wstring WorkspaceDir();

// Tìm kiếm mẫu không dấu (SearchKey: bỏ dấu + lowercase).
std::wstring SearchKey(const std::wstring& text);
// Trích các trường {{tên}} trong body.
std::vector<std::wstring> SnippetFields(const std::wstring& body);
// Thay {{tên}} bằng values; giữ nguyên nếu không có giá trị.
std::wstring RenderSnippet(const std::wstring& body,
                           const std::vector<std::pair<std::wstring, std::wstring>>& values);
// Tải catalog JSON từ HTTPS (không redirect). Trả false + error.
bool FetchCatalog(const std::wstring& url, Catalog& out, std::wstring& error);
// Parse catalog từ chuỗi JSON.
bool ParseCatalog(const std::wstring& json, Catalog& out, std::wstring& error);
bool SaveCatalogJson(const std::wstring& path, const Catalog& catalog);
bool LoadCatalogJson(const std::wstring& path, Catalog& out, std::wstring& error);

} // namespace ictckey
