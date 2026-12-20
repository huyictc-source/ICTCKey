#include "normalize.h"

#include <windows.h>
#include <cwctype>
#include <unordered_map>
#include <vector>

// NormalizeString / NORM_FORM đã có trong winnls.h (normaliz.dll).

namespace ictckey {

static std::wstring Normalize(const std::wstring& text, NORM_FORM form) {
    if (text.empty())
        return text;
    int needed = NormalizeString(form, text.c_str(), (int)text.size(), nullptr, 0);
    if (needed <= 0)
        return text;
    std::wstring out((size_t)needed, L'\0');
    if (NormalizeString(form, text.c_str(), (int)text.size(), out.data(), needed) <= 0)
        return text;
    // NormalizeString trả độ dài không gồm null terminator trong một số trường hợp.
    while (!out.empty() && out.back() == L'\0')
        out.pop_back();
    return out;
}

std::wstring ToNfc(const std::wstring& text) {
    return Normalize(text, NormalizationC);
}
std::wstring ToNfd(const std::wstring& text) {
    return Normalize(text, NormalizationD);
}

static std::wstring LocaleMap(const std::wstring& text, DWORD flags) {
    if (text.empty())
        return text;
    int needed =
        LCMapStringEx(L"vi-VN", flags, text.c_str(), (int)text.size(), nullptr, 0, nullptr, nullptr, 0);
    if (needed <= 0)
        return text;
    std::wstring out((size_t)needed, L'\0');
    if (LCMapStringEx(L"vi-VN", flags, text.c_str(), (int)text.size(), out.data(), needed, nullptr, nullptr,
                      0) <= 0)
        return text;
    return out;
}

std::wstring ToUpperVi(const std::wstring& text) {
    return LocaleMap(text, LCMAP_UPPERCASE | LCMAP_LINGUISTIC_CASING);
}

std::wstring ToLowerVi(const std::wstring& text) {
    return LocaleMap(text, LCMAP_LOWERCASE | LCMAP_LINGUISTIC_CASING);
}

std::wstring StripMarks(const std::wstring& text) {
    std::wstring nfd = ToNfd(text);
    std::wstring result;
    result.reserve(nfd.size());
    for (wchar_t c : nfd) {
        // Bỏ ký tự combining mark (Mn/Mc/Me) trong dải combining phổ biến.
        if ((c >= 0x0300 && c <= 0x036F) || (c >= 0x1AB0 && c <= 0x1AFF) || (c >= 0x1DC0 && c <= 0x1DFF) ||
            (c >= 0x20D0 && c <= 0x20FF) || (c >= 0xFE20 && c <= 0xFE2F))
            continue;
        result += (c == L'đ') ? L'd' : (c == L'Đ') ? L'D' : c;
    }
    return ToNfc(result);
}

std::vector<std::wstring> TextElements(const std::wstring& text) {
    // Gần đúng text element: ký tự cơ sở (kể cả surrogate pair) + các combining mark đi sau.
    std::vector<std::wstring> out;
    size_t i = 0;
    while (i < text.size()) {
        size_t start = i;
        wchar_t c = text[i];
        i++;
        if (c >= 0xD800 && c <= 0xDBFF && i < text.size())
            i++; // surrogate pair
        while (i < text.size()) {
            wchar_t m = text[i];
            bool combining = (m >= 0x0300 && m <= 0x036F) || (m >= 0x1AB0 && m <= 0x1AFF) ||
                             (m >= 0x1DC0 && m <= 0x1DFF) || (m >= 0x20D0 && m <= 0x20FF) ||
                             (m >= 0xFE20 && m <= 0xFE2F);
            if (!combining)
                break;
            i++;
        }
        out.push_back(text.substr(start, i - start));
    }
    return out;
}

bool IsLetter(wchar_t c) {
    return iswalpha(c) != 0 || (c >= 0xC0 && c <= 0x1EFF && c != 0xD7 && c != 0xF7);
}
bool IsDigit(wchar_t c) {
    return iswdigit(c) != 0;
}
bool IsLetterOrDigit(wchar_t c) {
    return iswalnum(c) != 0 || IsLetter(c);
}

// Cache kết quả LCMapStringEx theo từng ký tự.
static wchar_t MapChar(wchar_t c, DWORD flags) {
    static std::unordered_map<wchar_t, wchar_t> upperCache, lowerCache;
    auto& cache = flags == LCMAP_UPPERCASE ? upperCache : lowerCache;
    auto it = cache.find(c);
    if (it != cache.end())
        return it->second;
    wchar_t in[1] = {c}, out[8];
    int n = LCMapStringEx(L"vi-VN", flags, in, 1, out, 8, nullptr, nullptr, 0);
    wchar_t r = (n == 1) ? out[0] : c;
    cache[c] = r;
    return r;
}

wchar_t UpperChar(wchar_t c) {
    if (c < 0x80)
        return (wchar_t)towupper(c);
    return MapChar(c, LCMAP_UPPERCASE);
}
wchar_t LowerChar(wchar_t c) {
    if (c < 0x80)
        return (wchar_t)towlower(c);
    return MapChar(c, LCMAP_LOWERCASE);
}
bool IsUpperChar(wchar_t c) {
    return LowerChar(c) != c;
}

} // namespace ictckey
