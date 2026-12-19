#pragma once
#include <string>
#include <vector>

namespace ictckey {

// Chuẩn hóa Unicode NFC/NFD qua Windows NormalizeString (normaliz.dll).
std::wstring ToNfc(const std::wstring& text);
std::wstring ToNfd(const std::wstring& text);

// Đổi hoa/thường theo locale (mặc định "vi-VN" nếu có, fallback hệ thống).
std::wstring ToUpperVi(const std::wstring& text);
std::wstring ToLowerVi(const std::wstring& text);

// Bỏ dấu tiếng Việt: chuẩn hóa NFD rồi bỏ ký tự combining mark + đ→d.
std::wstring StripMarks(const std::wstring& text);

// Chia văn bản thành các "text element" xấp xỉ (ký tự cơ sở + combining marks đi kèm),
// tương đương StringInfo.GetTextElementEnumerator của .NET.
std::vector<std::wstring> TextElements(const std::wstring& text);

bool IsLetter(wchar_t c);
bool IsLetterOrDigit(wchar_t c);
bool IsDigit(wchar_t c);

// Hoa/thường Unicode theo locale vi-VN (cache per-char qua LCMapStringEx).
wchar_t UpperChar(wchar_t c);
wchar_t LowerChar(wchar_t c);
bool IsUpperChar(wchar_t c);

} // namespace ictckey
