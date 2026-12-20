#include "engine.h"
#include "normalize.h"

#include <unordered_set>
#include <unordered_map>
#include <cwctype>
#include <windows.h>

namespace ictckey {

static const wchar_t* VowelChars = L"aeiouy";
// Mỗi hàng: chữ không dấu rồi 5 thanh theo thứ tự sắc, huyền, hỏi, ngã, nặng.
static const wchar_t* Rows[] = {L"aáàảãạ", L"ăắằẳẵặ", L"âấầẩẫậ", L"eéèẻẽẹ", L"êếềểễệ", L"iíìỉĩị",
                                L"oóòỏõọ", L"ôốồổỗộ", L"ơớờởỡợ", L"uúùủũụ", L"ưứừửữự", L"yýỳỷỹỵ"};
static const std::unordered_set<std::wstring> Initials = {
    L"",  L"b",  L"c",   L"ch", L"d", L"đ",  L"g",  L"gh", L"gi", L"h", L"k",  L"kh", L"l", L"m",
    L"n", L"ng", L"ngh", L"nh", L"p", L"ph", L"qu", L"r",  L"s",  L"t", L"th", L"tr", L"v", L"x"};
static const std::unordered_set<std::wstring> Finals = {L"",   L"c",  L"ch", L"m", L"n",
                                                        L"ng", L"nh", L"p",  L"t"};
static const std::unordered_set<std::wstring> Nuclei = {
    L"a",   L"ă",   L"â",   L"e",   L"ê",   L"i",   L"o",   L"ô",   L"ơ",   L"u",   L"ư",
    L"y",   L"ai",  L"ao",  L"au",  L"ay",  L"âu",  L"ây",  L"eo",  L"êu",  L"ia",  L"iê",
    L"iu",  L"oa",  L"oă",  L"oe",  L"oi",  L"ôi",  L"ơi",  L"ua",  L"uâ",  L"uê",  L"uô",
    L"ui",  L"uy",  L"ưa",  L"ươ",  L"ưi",  L"ưu",  L"yê",  L"oai", L"oay", L"oeo", L"uai",
    L"uay", L"uây", L"uôi", L"ươi", L"ươu", L"uyê", L"iêu", L"yêu", L"uya", L"uyu"};

static wchar_t Lower(wchar_t c) {
    return LowerChar(c);
}
static wchar_t Upper(wchar_t c) {
    return UpperChar(c);
}
static bool IsUpperW(wchar_t c) {
    return IsUpperChar(c);
}
static bool IsAsciiLetter(wchar_t c) {
    return (c >= L'a' && c <= L'z') || (c >= L'A' && c <= L'Z');
}

VietEngine::VietEngine() {
    static const wchar_t DefKeys[TA_COUNT] = {
        L'z', L's', L'f', L'r', L'x', L'j', // 6 phím dấu
        L'a', L'e', L'o',                   // mũ â ê ô
        L'w', L'd'                          // móc/ươ, gạch đ
    };
    SetTelexKeys(DefKeys);
}

void VietEngine::SetTelexKeys(const wchar_t* keys) {
    for (int i = 0; i < 26; i++)
        KeyAct[i] = -1;
    for (int i = 0; i < TA_COUNT; i++) {
        wchar_t k = keys[i] ? (wchar_t)towlower(keys[i]) : 0;
        if (k >= L'a' && k <= L'z')
            KeyAct[k - L'a'] = i;
    }
}

void VietEngine::Reset() {
    Raw.clear();
    word.clear();
    tone = 0;
    Shown.clear();
}

void VietEngine::Feed(wchar_t c) {
    Raw += c;
    Rebuild();
}

void VietEngine::Backspace() {
    if (Raw.empty())
        return;
    Raw.pop_back();
    Rebuild();
}

bool VietEngine::WouldTransform(wchar_t c) {
    std::wstring before = Shown;
    std::wstring pending = Raw;
    Feed(c);
    bool plain = Shown == before + c;
    Raw = pending;
    Rebuild();
    return !plain;
}

void VietEngine::Rebuild() {
    word.clear();
    tone = 0;
    for (wchar_t c : Raw)
        Apply(c);
    Shown = Render();
}

bool VietEngine::IsValidSyllable() const {
    std::wstring text;
    text.reserve(word.size());
    for (const auto& l : word)
        text += Plain(l);
    size_t first = std::wstring::npos;
    for (size_t i = 0; i < text.size(); i++)
        if (IsVowelChar(text[i])) {
            first = i;
            break;
        }
    if (first == std::wstring::npos)
        return true;
    std::wstring initial = text.substr(0, first);
    if (initial == L"q" && text[first] == L'u') {
        initial = L"qu";
        first++;
    } else if (initial == L"g" && text[first] == L'i' && first + 1 < text.size() &&
               IsVowelChar(text[first + 1])) {
        initial = L"gi";
        first++;
    }
    if (!Initials.count(initial))
        return false;
    size_t end = first;
    while (end < text.size() && IsVowelChar(text[end]))
        end++;
    if (end == first)
        return false;
    std::wstring nucleus = text.substr(first, end - first), final = text.substr(end);
    if (!Nuclei.count(nucleus) || !Finals.count(final))
        return false;
    if (tone != 0 && tone != 1 && tone != 5 &&
        (final == L"c" || final == L"ch" || final == L"p" || final == L"t"))
        return false;
    return true;
}

// ---- Kiểm tra âm tiết cho từ đã hoàn chỉnh (dùng bởi proofreader) ----

// Bảng tra cứu dựng 1 lần: nguyên âm có thanh → {nguyên âm không thanh, số thanh}.
struct VowelMaps {
    std::unordered_map<wchar_t, wchar_t> base;
    std::unordered_map<wchar_t, int> tone;
    VowelMaps() {
        for (int r = 0; r < 12; r++)
            for (int i = 1; i <= 5; i++) {
                wchar_t c = Rows[r][i];
                base[c] = Rows[r][0];
                tone[c] = i; // 1 sắc 2 huyền 3 hỏi 4 ngã 5 nặng
            }
    }
};
static const VowelMaps g_vm;

static wchar_t VowelBase(wchar_t c) {
    auto it = g_vm.base.find(c);
    return it != g_vm.base.end() ? it->second : c;
}
static int ToneOf(wchar_t c) {
    auto it = g_vm.tone.find(c);
    return it != g_vm.tone.end() ? it->second : 0;
}

bool IsValidSyllableText(const std::wstring& word) {
    if (word.empty())
        return true;
    std::wstring w;
    w.reserve(word.size());
    int tone = 0;
    for (wchar_t c : word) {
        wchar_t lc = (wchar_t)towlower(c);
        w += VowelBase(lc);
        int t = ToneOf(lc);
        if (t)
            tone = t;
    }
    auto isV = [](wchar_t c) { return wcschr(L"aăâeêioôơuưy", c) != nullptr; };
    size_t first = std::wstring::npos;
    for (size_t i = 0; i < w.size(); i++)
        if (isV(w[i])) {
            first = i;
            break;
        }
    if (first == std::wstring::npos)
        return true; // không có nguyên âm: bỏ qua
    std::wstring initial = w.substr(0, first);
    if (initial == L"q" && w[first] == L'u') {
        initial = L"qu";
        first++;
    } else if (initial == L"g" && w[first] == L'i' && first + 1 < w.size() && isV(w[first + 1])) {
        initial = L"gi";
        first++;
    }
    if (!Initials.count(initial))
        return false;
    size_t end = first;
    while (end < w.size() && isV(w[end]))
        end++;
    if (end == first)
        return false;
    std::wstring nucleus = w.substr(first, end - first), fin = w.substr(end);
    if (!Nuclei.count(nucleus) || !Finals.count(fin))
        return false;
    // Sắc/huyền/hỏi/ngã không đứng trước âm cuối c, ch, p, t.
    if (tone != 0 && tone != 5 && (fin == L"c" || fin == L"ch" || fin == L"p" || fin == L"t"))
        return false;
    return true;
}

bool VietEngine::IsVowelChar(wchar_t c) {
    return wcschr(L"aăâeêioôơuưy", c) != nullptr;
}

wchar_t VietEngine::Plain(const Letter& l) {
    if (l.Base == L'd')
        return l.Mark == 4 ? L'đ' : L'd';
    int row = RowOf(l);
    return row < 0 ? l.Base : Rows[row][0];
}

int VietEngine::RowOf(const Letter& l) {
    switch (l.Base) {
    case L'a': return l.Mark == 2 ? 1 : l.Mark == 1 ? 2 : 0;
    case L'e': return l.Mark == 1 ? 4 : 3;
    case L'i': return 5;
    case L'o': return l.Mark == 1 ? 7 : l.Mark == 3 ? 8 : 6;
    case L'u': return l.Mark == 3 ? 10 : 9;
    case L'y': return 11;
    }
    return -1;
}

bool VietEngine::IsVowel(const Letter& l) {
    return wcschr(VowelChars, l.Base) != nullptr;
}

std::wstring VietEngine::Render() const {
    int toneAt = tone > 0 ? ToneIndex() : -1;
    std::wstring result;
    result.reserve(word.size());
    for (size_t i = 0; i < word.size(); i++) {
        const Letter& l = word[i];
        wchar_t ch;
        if (l.Base == L'd') {
            ch = l.Mark == 4 ? L'đ' : L'd';
        } else {
            int row = RowOf(l);
            ch = row < 0 ? l.Base : Rows[row][(int)i == toneAt ? tone : 0];
        }
        result += l.Upper ? Upper(ch) : ch;
    }
    return Decomposed ? ToNfd(result) : ToNfc(result);
}

// Vị trí nguyên âm mang dấu thanh.
int VietEngine::ToneIndex() const {
    std::vector<int> idx;
    for (size_t i = 0; i < word.size(); i++) {
        if (!IsVowel(word[i]))
            continue;
        if (word[i].Base == L'u' && i == 1 && word[0].Base == L'q' && i + 1 < word.size() &&
            IsVowel(word[i + 1]))
            continue;
        if (word[i].Base == L'i' && i == 1 && word[0].Base == L'g' && i + 1 < word.size() &&
            IsVowel(word[i + 1]))
            continue;
        idx.push_back((int)i);
    }
    if (idx.empty())
        return -1;
    if (idx.size() == 1)
        return idx[0];
    std::vector<int> marked;
    for (int i : idx) {
        const Letter& l = word[i];
        if ((l.Mark != 0 && l.Base != L'u') || (l.Base == L'u' && l.Mark == 3))
            marked.push_back(i);
    }
    if (!marked.empty())
        return marked.back();
    bool closed = idx.back() < (int)word.size() - 1;
    if (idx.size() >= 3)
        return idx[1];
    if (closed)
        return idx[1];
    std::wstring pair;
    pair += word[idx[0]].Base;
    pair += word[idx[1]].Base;
    if (ModernTone && (pair == L"oa" || pair == L"oe" || pair == L"uy"))
        return idx[1];
    return idx[0];
}

void VietEngine::Plainly(wchar_t ch) {
    Letter l;
    l.Base = Lower(ch);
    l.Upper = IsUpperW(ch);
    word.push_back(l);
}

void VietEngine::Apply(wchar_t ch) {
    wchar_t c = Lower(ch);
    bool up = IsUpperW(ch);
    if (Method == InputMethod::Vni) {
        if (ApplyVni(c, up, ch))
            return;
    } else if (ApplyTelex(c, up, ch))
        return;
    Plainly(ch);
}

bool VietEngine::ApplyTelex(wchar_t c, bool up, wchar_t ch) {
    if (AllowFreeLetters && word.empty() && wcschr(L"fjwz", c))
        return false;
    int quick = -1;
    if (QuickTelex) {
        const wchar_t* q = wcschr(L"cgknpqt", c);
        if (q)
            quick = (int)(q - L"cgknpqt");
    }
    if (quick >= 0 && !word.empty() && word.back().Base == c && word.back().Mark == 0 && !word.back().Quick) {
        word.back().Quick = true;
        Letter second;
        second.Base = L"hihghuh"[quick];
        second.Upper = up;
        word.push_back(second);
        return true;
    }
    int act = (c >= L'a' && c <= L'z') ? KeyAct[c - L'a'] : -1;
    switch (act) {
    case TA_TONE0: return Tone(0, ch);
    case TA_TONE1: return Tone(1, ch);
    case TA_TONE2: return Tone(2, ch);
    case TA_TONE3: return Tone(3, ch);
    case TA_TONE4: return Tone(4, ch);
    case TA_TONE5: return Tone(5, ch);
    case TA_ROOF_A: return Circumflex(L'a', ch);
    case TA_ROOF_E: return Circumflex(L'e', ch);
    case TA_ROOF_O: return Circumflex(L'o', ch);
    case TA_HOOK: return Method != InputMethod::SimpleTelex ? HornOrBreve(ch, true) : HornOrBreve(ch, false);
    case TA_DMARK: return Stroke(ch);
    }
    return false;
}

bool VietEngine::ApplyVni(wchar_t c, bool up, wchar_t ch) {
    switch (c) {
    case L'1': return Tone(1, ch);
    case L'2': return Tone(2, ch);
    case L'3': return Tone(3, ch);
    case L'4': return Tone(4, ch);
    case L'5': return Tone(5, ch);
    case L'0': return Tone(0, ch);
    case L'6': return Circumflex(L'*', ch);
    case L'7': return HornOrBreve(ch, false, true);
    case L'8': return HornOrBreve(ch, false, false, true);
    case L'9': return Stroke(ch);
    }
    return false;
}

bool VietEngine::HasVowel() const {
    for (const auto& l : word)
        if (IsVowel(l))
            return true;
    return false;
}

bool VietEngine::Tone(int n, wchar_t ch) {
    if (!HasVowel() || (word.size() == 2 && word[0].Base == L'q' && word[1].Base == L'u'))
        return false;
    if (n == 0) {
        if (tone == 0)
            return false;
        tone = 0;
        return true;
    }
    if (tone == n) {
        tone = 0;
        Plainly(ch);
        return true;
    }
    tone = n;
    return true;
}

bool VietEngine::VowelAfter(size_t index) const {
    for (size_t i = index + 1; i < word.size(); i++)
        if (IsVowel(word[i]))
            return true;
    return false;
}

// c: 'a', 'e', 'o' (Telex) hoặc '*' (VNI: nguyên âm cuối thuộc a/e/o).
bool VietEngine::Circumflex(wchar_t c, wchar_t ch) {
    int target = -1;
    for (int i = (int)word.size() - 1; i >= 0; i--) {
        wchar_t b = word[i].Base;
        if (c == L'*' ? (b == L'a' || b == L'e' || b == L'o') : b == c) {
            target = i;
            break;
        }
    }
    if (target < 0 || (c != L'*' && VowelAfter((size_t)target)))
        return false;
    Letter l = word[target];
    if (l.Mark == 1) {
        l.Mark = 0;
        word[target] = l;
        Plainly(ch);
        return true;
    }
    if (c != L'*' && l.Mark != 0 && l.Mark != 2 && l.Mark != 3)
        return false;
    l.Mark = 1;
    word[target] = l;
    return true;
}

bool VietEngine::Stroke(wchar_t ch) {
    if (word.empty() || word[0].Base != L'd')
        return false;
    Letter l = word[0];
    if (l.Mark == 4) {
        l.Mark = 0;
        word[0] = l;
        Plainly(ch);
        return true;
    }
    l.Mark = 4;
    word[0] = l;
    return true;
}

bool VietEngine::UAfterQ(size_t i) const {
    return word[i].Base == L'u' && i > 0 && word[i - 1].Base == L'q';
}

// Telex 'w' / VNI '7' (râu) và '8' (trăng).
bool VietEngine::HornOrBreve(wchar_t ch, bool standalone, bool vniHorn, bool vniBreve) {
    bool vni = vniHorn || vniBreve;
    int target = -1;
    for (int i = (int)word.size() - 1; i >= 0; i--) {
        wchar_t b = word[i].Base;
        bool ok =
            vni ? (vniBreve ? b == L'a' : (b == L'o' || b == L'u')) : (b == L'a' || b == L'o' || b == L'u');
        if (ok && !UAfterQ((size_t)i)) {
            target = i;
            break;
        }
    }
    if (target < 0) {
        if (standalone && !HasVowel()) {
            Letter l;
            l.Base = L'u';
            l.Mark = 3;
            l.Upper = IsUpperW(ch);
            word.push_back(l);
            return true;
        }
        return false;
    }
    if (VowelAfter((size_t)target) && !vni && word[target].Base != L'u' && word[target].Base != L'o')
        return false;
    if (word[target].Base == L'o' && target > 0 && word[target - 1].Base == L'u' &&
        !UAfterQ((size_t)(target - 1))) {
        Letter u = word[target - 1], o = word[target];
        if (u.Mark == 3 && o.Mark == 3) {
            u.Mark = 0;
            o.Mark = 0;
            word[target - 1] = u;
            word[target] = o;
            Plainly(ch);
            return true;
        }
        u.Mark = 3;
        o.Mark = 3;
        word[target - 1] = u;
        word[target] = o;
        return true;
    }
    Letter l = word[target];
    int want = l.Base == L'a' ? 2 : 3;
    if (l.Mark == want) {
        if (word.size() == 1 && l.Base == L'u' && standalone) {
            word.clear();
            Plainly(ch);
            return true;
        }
        l.Mark = 0;
        word[target] = l;
        Plainly(ch);
        return true;
    }
    l.Mark = want;
    word[target] = l;
    return true;
}

} // namespace ictckey
