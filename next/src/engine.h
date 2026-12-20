#pragma once
#include <string>
#include <vector>

namespace ictckey {

enum class InputMethod { Telex = 0, Vni = 1, SimpleTelex = 2 };

// 11 tác vụ phím Telex có thể tùy biến (giống keymap.txt của UniKey).
enum TelexAct {
    TA_TONE0 = 0,
    TA_TONE1,
    TA_TONE2,
    TA_TONE3,
    TA_TONE4,
    TA_TONE5,
    TA_ROOF_A,
    TA_ROOF_E,
    TA_ROOF_O,
    TA_HOOK,
    TA_DMARK,
    TA_COUNT
};

// Bộ biến đổi phím → tiếng Việt. Thuần logic, không phụ thuộc hook Windows.
class VietEngine {
public:
    InputMethod Method = InputMethod::Telex;
    bool ModernTone = true;
    bool AllowFreeLetters = false;
    bool Decomposed = false;
    bool QuickTelex = false;

    std::wstring Raw;
    std::wstring Shown;

    VietEngine();

    // Đặt phím cho 11 tác vụ Telex (keys[TA_COUNT], mỗi phần tử 1 ký tự a-z).
    // Mặc định chuẩn Telex: z s f r x j a e o w d.
    void SetTelexKeys(const wchar_t* keys);

    void Reset();
    void Feed(wchar_t c);
    void Backspace();
    // Phím c có làm thay đổi từ so với việc chỉ chèn ký tự thô hay không.
    bool WouldTransform(wchar_t c);
    bool IsValidSyllable() const;
    bool Empty() const { return Raw.empty(); }
    size_t Length() const { return Raw.size(); }

private:
    struct Letter {
        wchar_t Base = 0; // chữ thường không dấu, hoặc chữ số/ký tự thường
        int Mark = 0;     // 0 không, 1 mũ (â ê ô), 2 trăng (ă), 3 râu (ơ ư), 4 gạch (đ)
        bool Upper = false;
        bool Quick = false; // đã dùng để gõ nhanh, không ghép tiếp
    };

    std::vector<Letter> word;
    int tone = 0;
    int KeyAct[26]; // 'a'..'z' → TelexAct, -1 = không phải phím tắt

    void Rebuild();
    void Apply(wchar_t ch);
    bool ApplyTelex(wchar_t c, bool up, wchar_t ch);
    bool ApplyVni(wchar_t c, bool up, wchar_t ch);
    bool HasVowel() const;
    bool Tone(int n, wchar_t ch);
    bool VowelAfter(size_t index) const;
    bool Circumflex(wchar_t c, wchar_t ch);
    bool Stroke(wchar_t ch);
    bool UAfterQ(size_t i) const;
    bool HornOrBreve(wchar_t ch, bool standalone, bool vniHorn = false, bool vniBreve = false);
    void Plainly(wchar_t ch);
    std::wstring Render() const;
    int ToneIndex() const;

    static bool IsVowelChar(wchar_t c);
    static bool IsVowel(const Letter& l);
    static wchar_t Plain(const Letter& l);
    static int RowOf(const Letter& l);
};

// Kiểm tra một từ tiếng Việt (đã có dấu) có phải âm tiết hợp lệ không.
// Dùng cho bộ rà soát: phát hiện lỗi đảo vị trí phím.
bool IsValidSyllableText(const std::wstring& word);

} // namespace ictckey
