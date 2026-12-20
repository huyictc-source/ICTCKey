#include "convert.h"
#include "normalize.h"

#include <cwctype>

namespace ictckey {

const wchar_t* const ConvertModeNames[7] = {
    L"Unicode dựng sẵn", L"Unicode tổ hợp",       L"Bỏ dấu tiếng Việt",       L"CHỮ HOA",
    L"chữ thường",       L"Viết Hoa Chữ Cái Đầu", L"Viết hoa chữ cái đầu câu"};

static std::wstring Title(const std::wstring& text) {
    std::wstring lower = ToLowerVi(ToNfc(text));
    std::wstring result;
    result.reserve(lower.size());
    bool start = true;
    for (wchar_t c : lower) {
        if (start && IsLetter(c)) {
            // Viết hoa ký tự đầu (BMP đủ cho tiếng Việt).
            result += (wchar_t)UpperChar(c);
        } else {
            result += c;
        }
        start = !IsLetterOrDigit(c) && c != L'\'' && c != 0x2019;
    }
    return result;
}

static std::wstring Sentences(const std::wstring& text) {
    std::wstring lower = ToLowerVi(ToNfc(text));
    std::wstring result;
    result.reserve(lower.size());
    bool start = true;
    for (wchar_t c : lower) {
        if (start && IsLetter(c)) {
            result += (wchar_t)UpperChar(c);
            start = false;
            continue;
        }
        result += c;
        if (c == L'.' || c == L'!' || c == L'?' || c == L'\n')
            start = true;
        else if (IsLetterOrDigit(c))
            start = false;
    }
    return result;
}

std::wstring TextConvert(const std::wstring& text, int mode) {
    if (text.empty())
        return L"";
    switch (mode) {
    case 0: return ToNfc(text);
    case 1: return ToNfd(text);
    case 2: return StripMarks(text);
    case 3: return ToUpperVi(ToNfc(text));
    case 4: return ToLowerVi(ToNfc(text));
    case 5: return Title(text);
    case 6: return Sentences(text);
    }
    return text;
}

} // namespace ictckey
