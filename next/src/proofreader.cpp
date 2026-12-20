#include "ui_internal.h"
#include "normalize.h"
#include "engine.h"

#include <cwctype>
#include <algorithm>
#include <set>

namespace ictckey {

// Ký tự "word": chữ cái (kể cả Latin mở rộng/tiếng Việt), số, '_' và combining mark.
static bool IsWordChar(wchar_t c) {
    if (c == L'_')
        return true;
    if (c >= L'0' && c <= L'9')
        return true;
    if ((c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z'))
        return true;
    if (c >= 0x0300 && c <= 0x036F)
        return true;
    if (c >= 0x00C0 && c <= 0x02AF)
        return true; // Latin-1 supplement + Extended-A/B
    if (c >= 0x1E00 && c <= 0x1EFF)
        return true; // Latin Extended Additional (tiếng Việt)
    return false;
}
static bool IsWordLetter(wchar_t c) {
    if (c == L'_')
        return false;
    if ((c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z'))
        return true;
    if (c >= 0x0300 && c <= 0x036F)
        return true;
    if (c >= 0x00C0 && c <= 0x02AF)
        return true;
    if (c >= 0x1E00 && c <= 0x1EFF)
        return true;
    return false;
}
static wchar_t LowerW(wchar_t c) {
    return LowerChar(c);
}

// ---------- Vùng được bảo vệ: URL, email, số thập phân ----------

static bool IsProtectedChar(wchar_t c) {
    return !iswspace(c) && c != L'<' && c != L'>';
}

static std::vector<std::pair<int, int>> ProtectedRanges(const std::wstring& text) {
    std::vector<std::pair<int, int>> ranges;
    size_t i = 0, n = text.size();
    while (i < n) {
        // URL: http(s)://... hoặc www....
        if ((i + 7 <= n && _wcsnicmp(text.c_str() + i, L"http://", 7) == 0) ||
            (i + 8 <= n && _wcsnicmp(text.c_str() + i, L"https://", 8) == 0) ||
            (i + 4 <= n && _wcsnicmp(text.c_str() + i, L"www.", 4) == 0)) {
            size_t j = i;
            while (j < n && IsProtectedChar(text[j]))
                j++;
            ranges.push_back({(int)i, (int)j});
            i = j;
            continue;
        }
        // email: word chars + @ + domain
        if (IsWordChar(text[i]) || text[i] == L'.' || text[i] == L'-' || text[i] == L'!' || text[i] == L'#' ||
            text[i] == L'$' || text[i] == L'%' || text[i] == L'&' || text[i] == L'\'' || text[i] == L'*' ||
            text[i] == L'+' || text[i] == L'/' || text[i] == L'=' || text[i] == L'?' || text[i] == L'^' ||
            text[i] == L'_' || text[i] == L'`' || text[i] == L'{' || text[i] == L'|' || text[i] == L'}' ||
            text[i] == L'~' || text[i] == L'-') {
            // thử nhận diện email: quét tới '@'
            size_t j = i;
            while (j < n && (IsWordChar(text[j]) || wcschr(L".!#$%&'*+/=?^_`{|}~-", text[j])))
                j++;
            if (j < n && text[j] == L'@') {
                size_t k = j + 1;
                while (k < n && (IsWordChar(text[k]) || text[k] == L'.' || text[k] == L'-'))
                    k++;
                // domain có ít nhất 1 dấu chấm + TLD chữ
                if (k > j + 1) {
                    size_t dot = text.rfind(L'.', k - 1);
                    if (dot != std::wstring::npos && dot > j + 1 && dot + 1 < k) {
                        bool tldAlpha = true;
                        for (size_t m = dot + 1; m < k; m++)
                            if (!iswalpha(text[m])) {
                                tldAlpha = false;
                                break;
                            }
                        if (tldAlpha && k - dot - 1 >= 2) {
                            ranges.push_back({(int)i, (int)k});
                            i = k;
                            continue;
                        }
                    }
                }
            }
            i++;
            continue;
        }
        // số thập phân: chữ số + [.,] + chữ số
        if (iswdigit(text[i])) {
            size_t j = i;
            while (j < n && iswdigit(text[j]))
                j++;
            if (j + 1 < n && (text[j] == L'.' || text[j] == L',') && iswdigit(text[j + 1])) {
                j += 2;
                while (j < n && iswdigit(text[j]))
                    j++;
                ranges.push_back({(int)i, (int)j});
                i = j;
                continue;
            }
            i++;
            continue;
        }
        i++;
    }
    return ranges;
}

// ---------- Cặp từ chính tả / diễn đạt ----------

struct WordPair {
    std::wstring wrong, right, group, reason;
};

static const WordPair Pairs[] = {
    // Chính tả
    {L"bổ xung", L"bổ sung", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"xữ lý", L"xử lý", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"sữ dụng", L"sử dụng", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"hổ trợ", L"hỗ trợ", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"kỷ thuật", L"kỹ thuật", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"sắp sếp", L"sắp xếp", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"sữ chữa", L"sửa chữa", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"quyễt định", L"quyết định", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"chuyễn đổi", L"chuyển đổi", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"thễ hiện", L"thể hiện", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"đề suất", L"đề xuất", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"kiễm tra", L"kiểm tra", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"thông tìn", L"thông tin", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"chuẫn bị", L"chuẩn bị", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"tài liêu", L"tài liệu", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"cở sở", L"cơ sở", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"chử ký", L"chữ ký", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"công vặn", L"công văn", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"trách nhiêm", L"trách nhiệm", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"tổ chứ", L"tổ chức", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"thực hiên", L"thực hiện", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"phê duyêt", L"phê duyệt", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"văn bãn", L"văn bản", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"trình bài", L"trình bày", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"điều chĩnh", L"điều chỉnh", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    // Diễn đạt
    {L"nguyên nhân là do", L"nguyên nhân là", L"Diễn đạt",
     L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"phối hợp cùng với", L"phối hợp với", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"nhằm mục đích để", L"để", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"do vậy cho nên", L"do vậy", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"để nhằm", L"để", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"một cách có hiệu quả", L"hiệu quả", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"trong khoảng thời gian từ", L"từ", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"lặp lại một lần nữa", L"lặp lại", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"có thể có khả năng", L"có thể", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"mang tính chất", L"mang tính", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"tiến hành thực hiện", L"thực hiện", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"hoàn toàn đầy đủ", L"đầy đủ", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    // Thêm: diễn đạt rườm rà phổ biến
    {L"tiến hành kiểm tra", L"kiểm tra", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"tiến hành rà soát", L"rà soát", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"tiến hành đánh giá", L"đánh giá", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"nhằm để", L"để", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"cũng như là", L"cũng như", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"theo như", L"theo", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"do bởi vì", L"vì", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"xin trân trọng cảm ơn", L"trân trọng cảm ơn", L"Diễn đạt",
     L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"chúng ta cần phải", L"cần", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"đã từng", L"đã", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"sẽ còn tiếp tục", L"sẽ tiếp tục", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"nhằm mục đích", L"nhằm", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"tiến hành lập", L"lập", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"tiến hành xây dựng", L"xây dựng", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"tiến hành triển khai", L"triển khai", L"Diễn đạt",
     L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"cần thiết phải", L"cần", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    {L"bắt buộc phải", L"phải", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
    // Hành chính
    {L"theo qui định", L"theo quy định", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"qui trình", L"quy trình", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"qui chế", L"quy chế", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"qui hoạch", L"quy hoạch", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"hội đông", L"hội đồng", L"Chính tả", L"Kiểm tra cách viết của cụm từ."},
    {L"căn cứ theo", L"căn cứ", L"Diễn đạt", L"Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh."},
};

static const wchar_t* const Reduplications[] = {
    L"từ",   L"dần",   L"ngày", L"năm", L"đều", L"xanh", L"đỏ",  L"trắng", L"vàng", L"cao", L"thấp",
    L"chậm", L"nhanh", L"nhẹ",  L"xa",  L"gần", L"mãi",  L"rất", L"thật",  L"lại",  L"rồi", L"không"};
static bool IsReduplication(const std::wstring& w) {
    std::wstring lw = w;
    for (auto& c : lw)
        c = LowerW(c);
    for (auto* r : Reduplications)
        if (lw == r)
            return true;
    return false;
}

// So khớp cụm `wrong` tại vị trí pos: các từ cách nhau bởi [ \t]+, không phân biệt hoa thường.
// Trả về độ dài khớp hoặc -1.
static int MatchPhrase(const std::wstring& text, size_t pos, const std::wstring& phrase) {
    // phrase lowercase; text compare case-insensitive; space trong phrase ↔ [ \t]+
    size_t p = 0, t = pos;
    while (p < phrase.size() && t < text.size()) {
        wchar_t pc = phrase[p], tc = text[t];
        if (pc == L' ') {
            // yêu cầu ít nhất 1 space/tab trong text
            if (tc != L' ' && tc != L'\t')
                return -1;
            while (t < text.size() && (text[t] == L' ' || text[t] == L'\t'))
                t++;
            while (p < phrase.size() && phrase[p] == L' ')
                p++;
            continue;
        }
        if (LowerW(tc) != pc)
            return -1;
        p++;
        t++;
    }
    if (p != phrase.size())
        return -1;
    // ranh giới từ: ký tự trước/sau không được là word char
    if (pos > 0 && IsWordChar(text[pos - 1]))
        return -1;
    if (t < text.size() && IsWordChar(text[t]))
        return -1;
    return (int)(t - pos);
}

static std::wstring LowerPhrase(const std::wstring& s) {
    std::wstring r = s;
    for (auto& c : r)
        c = LowerW(c);
    return r;
}

// Điều chỉnh hoa/thường cho replacement theo match gốc (giống C#).
static std::wstring MatchCase(const std::wstring& matched, const std::wstring& replacement) {
    if (matched.empty() || replacement.empty())
        return replacement;
    bool allUpper = true, firstUpper = IsUpperChar(matched[0]) != 0;
    for (wchar_t c : matched)
        if (!IsUpperChar(c)) {
            allUpper = false;
            break;
        }
    if (allUpper)
        return ToUpperVi(replacement);
    if (firstUpper) {
        std::wstring r = replacement;
        if (!r.empty())
            r[0] = UpperChar(r[0]);
        return r;
    }
    return replacement;
}

// ---------- Từ điển cá nhân ----------

static std::set<std::wstring> g_userWords; // lowercase

void SetProofreaderUserWords(const std::vector<std::wstring>& words) {
    g_userWords.clear();
    for (auto& w : words) {
        std::wstring lw = w;
        for (auto& c : lw)
            c = LowerW(c);
        if (!lw.empty())
            g_userWords.insert(lw);
    }
}

// Tách các từ (chữ/số) trong cụm, trả về dạng lowercase.
static std::vector<std::wstring> WordTokens(const std::wstring& s) {
    std::vector<std::wstring> out;
    std::wstring cur;
    for (wchar_t c : s) {
        if (IsWordLetter(c))
            cur += LowerW(c);
        else if (!cur.empty()) {
            out.push_back(cur);
            cur.clear();
        }
    }
    if (!cur.empty())
        out.push_back(cur);
    return out;
}

// Gợi ý "Từ lặp" bị bỏ qua nếu mọi từ trong cụm lặp đều có trong từ điển.
static bool UserWordExempt(const Suggestion& s) {
    if (s.group != L"Từ lặp" || g_userWords.empty())
        return false;
    auto toks = WordTokens(s.original);
    if (toks.empty())
        return false;
    for (auto& t : toks)
        if (!g_userWords.count(t))
            return false;
    return true;
}

std::vector<Suggestion> ReviewText(const std::wstring& text) {
    std::vector<Suggestion> out;
    auto protectedRanges = ProtectedRanges(text);
    auto isProtected = [&](int start, int end) {
        for (auto& r : protectedRanges)
            if (start < r.second && end > r.first)
                return true;
        return false;
    };

    // 1) Chính tả + diễn đạt
    for (const auto& pair : Pairs) {
        std::wstring wrong = LowerPhrase(pair.wrong);
        size_t pos = 0;
        while (pos < text.size()) {
            int len = MatchPhrase(text, pos, wrong);
            if (len > 0) {
                std::wstring matched = text.substr(pos, (size_t)len);
                if (!isProtected((int)pos, (int)pos + len)) {
                    out.push_back(
                        {(int)pos, matched, MatchCase(matched, pair.right), pair.group, pair.reason});
                }
                pos += (size_t)len;
            } else
                pos++;
        }
    }

    // 2) Từ lặp: word [ \t]+ word (không phân biệt hoa thường)
    {
        size_t i = 0, n = text.size();
        while (i < n) {
            if (!IsWordLetter(text[i])) {
                i++;
                continue;
            }
            size_t ws = i;
            while (i < n && IsWordLetter(text[i]))
                i++;
            std::wstring word = text.substr(ws, i - ws);
            // khoảng trắng
            size_t sp = i;
            while (i < n && (text[i] == L' ' || text[i] == L'\t'))
                i++;
            if (i == sp)
                continue;
            size_t ws2 = i;
            while (i < n && IsWordLetter(text[i]))
                i++;
            if (i == ws2)
                continue;
            std::wstring word2 = text.substr(ws2, i - ws2);
            std::wstring l1 = word, l2 = word2;
            for (auto& c : l1)
                c = LowerW(c);
            for (auto& c : l2)
                c = LowerW(c);
            if (l1 == l2 && !IsReduplication(l1)) {
                int start = (int)ws, end = (int)i;
                if (!isProtected(start, end)) {
                    out.push_back({start, text.substr(ws, i - ws), word, L"Từ lặp",
                                   L"Kiểm tra xem từ này có bị lặp khi nhập văn bản."});
                }
            }
        }
    }

    // 3) Khoảng trắng trước dấu câu [,;:!?…]
    for (size_t i = 0; i < text.size(); i++) {
        if (wcschr(L",;:!?\x2026", text[i])) {
            // lùi lại qua space/tab
            size_t j = i;
            while (j > 0 && (text[j - 1] == L' ' || text[j - 1] == L'\t'))
                j--;
            if (j < i && j > 0 && IsWordLetter(text[j - 1])) {
                int start = (int)j, end = (int)i;
                if (!isProtected(start, end)) {
                    out.push_back(
                        {start, text.substr(j, i - j), L"", L"Dấu câu", L"Bỏ khoảng trắng trước dấu câu."});
                }
            }
        }
    }

    // 4) Nhiều khoảng trắng liên tiếp giữa 2 ký tự không phải space
    for (size_t i = 0; i + 1 < text.size();) {
        if (text[i] == L' ') {
            size_t j = i;
            while (j < text.size() && text[j] == L' ')
                j++;
            if (j - i >= 2 && i > 0 && j < text.size() && !iswspace(text[i - 1]) && !iswspace(text[j])) {
                int start = (int)i, end = (int)j;
                if (!isProtected(start, end)) {
                    out.push_back({start, text.substr(i, j - i), L" ", L"Khoảng trắng",
                                   L"Gộp nhiều khoảng trắng liên tiếp thành một."});
                }
            }
            i = j;
        } else
            i++;
    }

    // 5) Thiếu khoảng trắng sau dấu câu: letter [ \t]* punct letter
    for (size_t i = 1; i + 1 < text.size(); i++) {
        if (wcschr(L",;!?", text[i]) && IsWordLetter(text[i + 1])) {
            // đảm bảo trước punct có letter (bỏ qua space)
            size_t k = i;
            while (k > 0 && (text[k - 1] == L' ' || text[k - 1] == L'\t'))
                k--;
            if (k > 0 && IsWordLetter(text[k - 1]) && IsWordLetter(text[i + 1])) {
                std::wstring orig = text.substr(i, 1);
                if (!isProtected((int)i, (int)i + 1)) {
                    out.push_back({(int)i, orig, orig + L" ", L"Dấu câu", L"Thêm khoảng trắng sau dấu câu."});
                }
            }
        }
    }

    // 6) Lỗi đảo vị trí phím: hoán đổi 2 ký tự kề nhau → âm tiết hợp lệ
    {
        size_t i = 0, n = text.size();
        while (i < n) {
            if (!IsWordLetter(text[i])) {
                i++;
                continue;
            }
            size_t ws = i;
            while (i < n && IsWordLetter(text[i]))
                i++;
            size_t len = i - ws;
            if (len < 3 || len > 12)
                continue;
            std::wstring word = text.substr(ws, len);
            bool hasCombining = false;
            for (wchar_t c : word)
                if (c >= 0x0300 && c <= 0x036F) {
                    hasCombining = true;
                    break;
                }
            if (hasCombining)
                continue; // NFD: hoán đổi wchar sẽ tách dấu khỏi nguyên âm
            if (isProtected((int)ws, (int)i))
                continue;
            if (g_userWords.count(LowerPhrase(word)))
                continue;
            if (IsValidSyllableText(word))
                continue;
            for (size_t k = 0; k + 1 < len; k++) {
                std::wstring cand = word;
                std::swap(cand[k], cand[k + 1]);
                if (cand == word || !IsValidSyllableText(cand))
                    continue;
                out.push_back({(int)ws, word, MatchCase(word, cand), L"Chính tả",
                               L"Có thể bạn đã gõ đảo vị trí hai phím."});
                break; // chỉ gợi ý phương án đầu tiên
            }
        }
    }

    // Sắp xếp theo start, lọc chồng lấn (giữ cái bắt đầu trước; nếu trùng start giữ cái dài hơn? C# OrderBy
    // Start).
    std::stable_sort(out.begin(), out.end(),
                     [](const Suggestion& a, const Suggestion& b) { return a.start < b.start; });
    std::vector<Suggestion> result;
    int lastEnd = -1;
    for (auto& s : out) {
        int end = s.start + (int)s.original.size();
        if (s.start < lastEnd)
            continue; // chồng lấn → bỏ
        if (UserWordExempt(s))
            continue; // từ điển cá nhân
        lastEnd = end;
        result.push_back(s);
    }
    return result;
}

} // namespace ictckey
