#include "json.h"

#include <cmath>
#include <cstdio>
#include <cwchar>
#include <cstdlib>

namespace ictckey {

struct Parser {
    const wchar_t* p;
    const wchar_t* end;
    bool ok = true;

    explicit Parser(const std::wstring& s) : p(s.data()), end(s.data() + s.size()) {}

    void SkipWs() {
        while (p < end && (*p == L' ' || *p == L'\t' || *p == L'\r' || *p == L'\n'))
            p++;
    }
    bool Eat(wchar_t c) {
        SkipWs();
        if (p < end && *p == c) {
            p++;
            return true;
        }
        ok = false;
        return false;
    }
    bool Literal(const wchar_t* word) {
        size_t n = wcslen(word);
        if ((size_t)(end - p) >= n && wmemcmp(p, word, n) == 0) {
            p += n;
            return true;
        }
        ok = false;
        return false;
    }
    wchar_t Peek() {
        SkipWs();
        return p < end ? *p : L'\0';
    }

    bool ParseValue(JsonValue& v) {
        SkipWs();
        if (p >= end) {
            ok = false;
            return false;
        }
        wchar_t c = *p;
        if (c == L'{')
            return ParseObject(v);
        if (c == L'[')
            return ParseArray(v);
        if (c == L'"') {
            v.type = JsonValue::String;
            return ParseString(v.string);
        }
        if (c == L't') {
            v.type = JsonValue::Bool;
            v.boolean = true;
            return Literal(L"true");
        }
        if (c == L'f') {
            v.type = JsonValue::Bool;
            v.boolean = false;
            return Literal(L"false");
        }
        if (c == L'n') {
            v.type = JsonValue::Null;
            return Literal(L"null");
        }
        return ParseNumber(v);
    }

    bool ParseObject(JsonValue& v) {
        v.type = JsonValue::Object;
        p++; // '{'
        if (Eat(L'}'))
            return true;
        while (ok) {
            SkipWs();
            if (p >= end || *p != L'"') {
                ok = false;
                return false;
            }
            std::wstring key;
            if (!ParseString(key))
                return false;
            if (!Eat(L':'))
                return false;
            JsonValue val;
            if (!ParseValue(val))
                return false;
            v.object[key] = std::move(val);
            SkipWs();
            if (p < end && *p == L',') {
                p++;
                continue;
            }
            if (p < end && *p == L'}') {
                p++;
                return true;
            }
            ok = false;
            return false;
        }
        return false;
    }

    bool ParseArray(JsonValue& v) {
        v.type = JsonValue::Array;
        p++; // '['
        if (Eat(L']'))
            return true;
        while (ok) {
            JsonValue val;
            if (!ParseValue(val))
                return false;
            v.array.push_back(std::move(val));
            SkipWs();
            if (p < end && *p == L',') {
                p++;
                continue;
            }
            if (p < end && *p == L']') {
                p++;
                return true;
            }
            ok = false;
            return false;
        }
        return false;
    }

    static void AppendUtf16(std::wstring& out, unsigned cp) {
        if (cp < 0x10000) {
            out += (wchar_t)cp;
        } else {
            cp -= 0x10000;
            out += (wchar_t)(0xD800 + (cp >> 10));
            out += (wchar_t)(0xDC00 + (cp & 0x3FF));
        }
    }

    bool ParseString(std::wstring& out) {
        if (p >= end || *p != L'"') {
            ok = false;
            return false;
        }
        p++;
        out.clear();
        while (p < end) {
            wchar_t c = *p++;
            if (c == L'"')
                return true;
            if (c == L'\\') {
                if (p >= end)
                    break;
                wchar_t e = *p++;
                switch (e) {
                case L'"': out += L'"'; break;
                case L'\\': out += L'\\'; break;
                case L'/': out += L'/'; break;
                case L'b': out += L'\b'; break;
                case L'f': out += L'\f'; break;
                case L'n': out += L'\n'; break;
                case L'r': out += L'\r'; break;
                case L't': out += L'\t'; break;
                case L'u': {
                    if (end - p < 4) {
                        ok = false;
                        return false;
                    }
                    unsigned cp = 0;
                    for (int i = 0; i < 4; i++) {
                        wchar_t h = *p++;
                        cp <<= 4;
                        if (h >= L'0' && h <= L'9')
                            cp += h - L'0';
                        else if (h >= L'a' && h <= L'f')
                            cp += h - L'a' + 10;
                        else if (h >= L'A' && h <= L'F')
                            cp += h - L'A' + 10;
                        else {
                            ok = false;
                            return false;
                        }
                    }
                    // Ghép surrogate pair.
                    if (cp >= 0xD800 && cp <= 0xDBFF && end - p >= 6 && p[0] == L'\\' && p[1] == L'u') {
                        unsigned lo = 0;
                        bool valid = true;
                        for (int i = 0; i < 4; i++) {
                            wchar_t h = p[2 + i];
                            lo <<= 4;
                            if (h >= L'0' && h <= L'9')
                                lo += h - L'0';
                            else if (h >= L'a' && h <= L'f')
                                lo += h - L'a' + 10;
                            else if (h >= L'A' && h <= L'F')
                                lo += h - L'A' + 10;
                            else {
                                valid = false;
                                break;
                            }
                        }
                        if (valid && lo >= 0xDC00 && lo <= 0xDFFF) {
                            p += 6;
                            cp = 0x10000 + ((cp - 0xD800) << 10) + (lo - 0xDC00);
                        }
                    }
                    AppendUtf16(out, cp);
                    break;
                }
                default: ok = false; return false;
                }
            } else {
                out += c;
            }
        }
        ok = false;
        return false;
    }

    bool ParseNumber(JsonValue& v) {
        const wchar_t* start = p;
        if (p < end && (*p == L'-' || *p == L'+'))
            p++;
        while (p < end && iswdigit(*p))
            p++;
        if (p < end && *p == L'.') {
            p++;
            while (p < end && iswdigit(*p))
                p++;
        }
        if (p < end && (*p == L'e' || *p == L'E')) {
            p++;
            if (p < end && (*p == L'-' || *p == L'+'))
                p++;
            while (p < end && iswdigit(*p))
                p++;
        }
        if (p == start) {
            ok = false;
            return false;
        }
        v.type = JsonValue::Number;
        v.number = wcstod(std::wstring(start, p - start).c_str(), nullptr);
        return true;
    }
};

bool JsonParse(const std::wstring& text, JsonValue& out) {
    Parser parser(text);
    if (!parser.ParseValue(out))
        return false;
    parser.SkipWs();
    return parser.ok && parser.p == parser.end;
}

static void WriteString(std::wstring& out, const std::wstring& s) {
    out += L'"';
    wchar_t buf[8];
    for (wchar_t c : s) {
        switch (c) {
        case L'"': out += L"\\\""; break;
        case L'\\': out += L"\\\\"; break;
        case L'\b': out += L"\\b"; break;
        case L'\f': out += L"\\f"; break;
        case L'\n': out += L"\\n"; break;
        case L'\r': out += L"\\r"; break;
        case L'\t': out += L"\\t"; break;
        default:
            if (c < 0x20) {
                swprintf(buf, 8, L"\\u%04x", (unsigned)c);
                out += buf;
            } else {
                out += c;
            }
        }
    }
    out += L'"';
}

static void WriteValue(std::wstring& out, const JsonValue& v, int indent, int depth, bool pretty) {
    const wchar_t* pad = pretty ? L"  " : L"";
    switch (v.type) {
    case JsonValue::Null: out += L"null"; break;
    case JsonValue::Bool: out += v.boolean ? L"true" : L"false"; break;
    case JsonValue::Number: {
        wchar_t buf[64];
        double iv;
        if (modf(v.number, &iv) == 0.0 && fabs(v.number) < 9e15)
            swprintf(buf, 64, L"%lld", (long long)v.number);
        else
            swprintf(buf, 64, L"%.15g", v.number);
        out += buf;
        break;
    }
    case JsonValue::String: WriteString(out, v.string); break;
    case JsonValue::Array: {
        out += L'[';
        bool first = true;
        for (const auto& item : v.array) {
            if (!first)
                out += L',';
            first = false;
            if (pretty) {
                out += L'\n';
                for (int i = 0; i < (depth + 1) * 2; i++)
                    out += L' ';
            }
            WriteValue(out, item, indent, depth + 1, pretty);
        }
        if (pretty && !v.array.empty()) {
            out += L'\n';
            for (int i = 0; i < depth * 2; i++)
                out += L' ';
        }
        out += L']';
        break;
    }
    case JsonValue::Object: {
        out += L'{';
        bool first = true;
        for (const auto& kv : v.object) {
            if (!first)
                out += L',';
            first = false;
            if (pretty) {
                out += L'\n';
                for (int i = 0; i < (depth + 1) * 2; i++)
                    out += L' ';
            }
            WriteString(out, kv.first);
            out += L':';
            if (pretty)
                out += L' ';
            WriteValue(out, kv.second, indent, depth + 1, pretty);
        }
        if (pretty && !v.object.empty()) {
            out += L'\n';
            for (int i = 0; i < depth * 2; i++)
                out += L' ';
        }
        out += L'}';
        break;
    }
    }
    (void)pad;
    (void)indent;
}

std::wstring JsonWrite(const JsonValue& value, bool pretty) {
    std::wstring out;
    WriteValue(out, value, 0, 0, pretty);
    return out;
}

} // namespace ictckey
