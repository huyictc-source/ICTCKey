using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ICTCKey
{
    internal enum InputMethod { Telex = 0, Vni = 1, SimpleTelex = 2 }

    // Bộ biến đổi phím → tiếng Việt. Thuần logic, không phụ thuộc Windows.
    internal sealed class VietEngine
    {
        private struct Letter
        {
            public char Base;   // chữ thường không dấu, hoặc chữ số/ký tự thường
            public int Mark;    // 0 không, 1 mũ (â ê ô), 2 trăng (ă), 3 râu (ơ ư), 4 gạch (đ)
            public bool Upper;
            public bool Quick; // đã dùng để gõ nhanh, không ghép tiếp
        }

        private const string Vowels = "aeiouy";
        // Mỗi hàng: chữ không dấu rồi 5 thanh theo thứ tự sắc, huyền, hỏi, ngã, nặng.
        private static readonly string[] Rows =
        {
            "aáàảãạ", "ăắằẳẵặ", "âấầẩẫậ", "eéèẻẽẹ", "êếềểễệ", "iíìỉĩị",
            "oóòỏõọ", "ôốồổỗộ", "ơớờởỡợ", "uúùủũụ", "ưứừửữự", "yýỳỷỹỵ"
        };
        private static readonly HashSet<string> Initials = new HashSet<string>
        {
            "", "b", "c", "ch", "d", "đ", "g", "gh", "gi", "h", "k", "kh", "l", "m", "n", "ng", "ngh", "nh",
            "p", "ph", "qu", "r", "s", "t", "th", "tr", "v", "x"
        };
        private static readonly HashSet<string> Finals = new HashSet<string>
            { "", "c", "ch", "m", "n", "ng", "nh", "p", "t" };
        private static readonly HashSet<string> Nuclei = new HashSet<string>
        {
            "a", "ă", "â", "e", "ê", "i", "o", "ô", "ơ", "u", "ư", "y",
            "ai", "ao", "au", "ay", "âu", "ây", "eo", "êu", "ia", "iê", "iu", "oa", "oă", "oe", "oi", "ôi", "ơi",
            "ua", "uâ", "uê", "uô", "ui", "uy", "ưa", "ươ", "ưi", "ưu", "yê",
            "oai", "oay", "oeo", "uai", "uay", "uây", "uôi", "ươi", "ươu", "uyê", "iêu", "yêu", "uya", "uyu"
        };

        private readonly List<Letter> word = new List<Letter>();
        private readonly StringBuilder raw = new StringBuilder();
        private int tone;

        public InputMethod Method = InputMethod.Telex;
        public bool ModernTone = true;
        public bool AllowFreeLetters;
        public bool FreeTone;      // cho phép đặt dấu thanh ở bất kỳ vị trí nguyên âm (như EVKey)
        public bool Decomposed;
        public bool QuickTelex;

        public string Raw { get { return raw.ToString(); } }
        public int Length { get { return raw.Length; } }
        public bool Empty { get { return raw.Length == 0; } }
        public string Shown { get; private set; }

        public VietEngine() { Shown = ""; }

        public void Reset()
        {
            raw.Length = 0;
            word.Clear();
            tone = 0;
            Shown = "";
        }

        public void Feed(char c)
        {
            raw.Append(c);
            Rebuild();
        }

        public void Backspace()
        {
            if (raw.Length == 0) return;
            raw.Length--;
            Rebuild();
        }

        // Có phím c làm thay đổi từ so với việc chỉ chèn ký tự thô hay không.
        public bool WouldTransform(char c)
        {
            string before = Shown;
            string pending = Raw;
            Feed(c);
            bool plain = Shown == before + c;
            raw.Length = 0;
            raw.Append(pending);
            Rebuild();
            return !plain;
        }

        private void Rebuild()
        {
            word.Clear();
            tone = 0;
            foreach (char c in raw.ToString()) Apply(c);
            Shown = Render();
        }

        public bool IsValidSyllable()
        {
            var s = new StringBuilder();
            foreach (var letter in word) s.Append(Plain(letter));
            string text = s.ToString();
            int first = -1;
            for (int i = 0; i < text.Length; i++)
                if (IsVowelChar(text[i])) { first = i; break; }
            if (first < 0) return true;
            string initial = text.Substring(0, first);
            if (initial == "q" && text[first] == 'u') { initial = "qu"; first++; }
            else if (initial == "g" && text[first] == 'i' && first + 1 < text.Length && IsVowelChar(text[first + 1]))
            { initial = "gi"; first++; }
            if (!Initials.Contains(initial)) return false;
            int end = first;
            while (end < text.Length && IsVowelChar(text[end])) end++;
            if (end == first) return false;
            string nucleus = text.Substring(first, end - first), final = text.Substring(end);
            if (!Nuclei.Contains(nucleus) || !Finals.Contains(final)) return false;
            if (tone != 0 && tone != 1 && tone != 5 && (final == "c" || final == "ch" || final == "p" || final == "t")) return false;
            return true;
        }

        private static bool IsVowelChar(char c)
        {
            return "aăâeêioôơuưy".IndexOf(c) >= 0;
        }

        private static char Plain(Letter l)
        {
            if (l.Base == 'd') return l.Mark == 4 ? 'đ' : 'd';
            int row = RowOf(l);
            return row < 0 ? l.Base : Rows[row][0];
        }

        private static int RowOf(Letter l)
        {
            switch (l.Base)
            {
                case 'a': return l.Mark == 2 ? 1 : l.Mark == 1 ? 2 : 0;
                case 'e': return l.Mark == 1 ? 4 : 3;
                case 'i': return 5;
                case 'o': return l.Mark == 1 ? 7 : l.Mark == 3 ? 8 : 6;
                case 'u': return l.Mark == 3 ? 10 : 9;
                case 'y': return 11;
            }
            return -1;
        }

        private static bool IsVowel(Letter l) { return Vowels.IndexOf(l.Base) >= 0; }

        private string Render()
        {
            int toneAt = tone > 0 ? ToneIndex() : -1;
            var sb = new StringBuilder();
            for (int i = 0; i < word.Count; i++)
            {
                var l = word[i];
                char ch;
                if (l.Base == 'd') ch = l.Mark == 4 ? 'đ' : 'd';
                else
                {
                    int row = RowOf(l);
                    ch = row < 0 ? l.Base : Rows[row][i == toneAt ? tone : 0];
                }
                sb.Append(l.Upper ? Char.ToUpper(ch, CultureInfo.InvariantCulture) : ch);
            }
            string result = sb.ToString();
            return Decomposed ? result.Normalize(NormalizationForm.FormD) : result.Normalize(NormalizationForm.FormC);
        }

        // Vị trí nguyên âm mang dấu thanh.
        private int ToneIndex()
        {
            var idx = new List<int>();
            for (int i = 0; i < word.Count; i++)
            {
                if (!IsVowel(word[i])) continue;
                if (word[i].Base == 'u' && i == 1 && word[0].Base == 'q' && i + 1 < word.Count && IsVowel(word[i + 1])) continue;
                if (word[i].Base == 'i' && i == 1 && word[0].Base == 'g' && i + 1 < word.Count && IsVowel(word[i + 1])) continue;
                idx.Add(i);
            }
            if (idx.Count == 0) return -1;
            if (idx.Count == 1) return idx[0];
            // Chế độ đặt dấu tự do: đặt thanh vào nguyên âm cuối cùng có dấu phụ,
            // hoặc nếu không có dấu phụ thì vào nguyên âm cuối trong nhóm.
            if (FreeTone)
            {
                for (int k = idx.Count - 1; k >= 0; k--)
                    if (word[idx[k]].Mark != 0) return idx[k];
                return idx[idx.Count - 1];
            }
            var marked = idx.Where(i => word[i].Mark != 0 && word[i].Base != 'u' || word[i].Base == 'u' && word[i].Mark == 3).ToList();
            if (marked.Count > 0) return marked[marked.Count - 1];
            bool closed = idx[idx.Count - 1] < word.Count - 1;
            if (idx.Count >= 3) return idx[1];
            if (closed) return idx[1];
            string pair = new string(new[] { word[idx[0]].Base, word[idx[1]].Base });
            if (ModernTone && (pair == "oa" || pair == "oe" || pair == "uy")) return idx[1];
            return idx[0];
        }

        private void Plainly(char ch)
        {
            word.Add(new Letter { Base = Char.ToLowerInvariant(ch), Upper = Char.IsUpper(ch) });
        }

        private void Apply(char ch)
        {
            char c = Char.ToLowerInvariant(ch);
            bool up = Char.IsUpper(ch);
            if (Method == InputMethod.Vni)
            {
                if (ApplyVni(c, up, ch)) return;
            }
            else if (ApplyTelex(c, up, ch)) return;
            Plainly(ch);
        }

        private bool ApplyTelex(char c, bool up, char ch)
        {
            if (AllowFreeLetters && word.Count == 0 && "fjwz".IndexOf(c) >= 0) return false;
            int quick = QuickTelex ? "cgknpqt".IndexOf(c) : -1;
            if (quick >= 0 && word.Count > 0 && word[word.Count - 1].Base == c && word[word.Count - 1].Mark == 0 && !word[word.Count - 1].Quick)
            {
                var first = word[word.Count - 1];
                first.Quick = true;
                word[word.Count - 1] = first;
                char second = "hihghuh"[quick];
                word.Add(new Letter { Base = second, Upper = up });
                return true;
            }
            switch (c)
            {
                case 'a': case 'e': case 'o': return Circumflex(c, ch);
                case 'd': return Stroke(ch);
                case 'w': return Method != InputMethod.SimpleTelex ? HornOrBreve(ch, true) : HornOrBreve(ch, false);
                case 's': return Tone(1, ch);
                case 'f': return Tone(2, ch);
                case 'r': return Tone(3, ch);
                case 'x': return Tone(4, ch);
                case 'j': return Tone(5, ch);
                case 'z': return Tone(0, ch);
            }
            return false;
        }

        private bool ApplyVni(char c, bool up, char ch)
        {
            switch (c)
            {
                case '1': return Tone(1, ch);
                case '2': return Tone(2, ch);
                case '3': return Tone(3, ch);
                case '4': return Tone(4, ch);
                case '5': return Tone(5, ch);
                case '0': return Tone(0, ch);
                case '6': return Circumflex('*', ch);
                case '7': return HornOrBreve(ch, false, true);
                case '8': return HornOrBreve(ch, false, false, true);
                case '9': return Stroke(ch);
            }
            return false;
        }

        private bool HasVowel()
        {
            return word.Any(IsVowel);
        }

        private bool Tone(int n, char ch)
        {
            if (!HasVowel() || (word.Count == 2 && word[0].Base == 'q' && word[1].Base == 'u')) return false;
            if (n == 0)
            {
                if (tone == 0) return false;
                tone = 0;
                return true;
            }
            if (tone == n)
            {
                tone = 0;
                Plainly(ch);
                return true;
            }
            tone = n;
            return true;
        }

        private bool VowelAfter(int index)
        {
            for (int i = index + 1; i < word.Count; i++) if (IsVowel(word[i])) return true;
            return false;
        }

        // c: 'a', 'e', 'o' (Telex) hoặc '*' (VNI: nguyên âm cuối thuộc a/e/o).
        private bool Circumflex(char c, char ch)
        {
            int target = -1;
            for (int i = word.Count - 1; i >= 0; i--)
            {
                char b = word[i].Base;
                if (c == '*' ? (b == 'a' || b == 'e' || b == 'o') : b == c) { target = i; break; }
            }
            if (target < 0 || (c != '*' && VowelAfter(target))) return false;
            var l = word[target];
            if (l.Mark == 1)
            {
                l.Mark = 0;
                word[target] = l;
                Plainly(ch);
                return true;
            }
            if (c != '*' && l.Mark != 0 && l.Mark != 2 && l.Mark != 3) return false;
            l.Mark = 1;
            word[target] = l;
            return true;
        }

        private bool Stroke(char ch)
        {
            if (word.Count == 0 || word[0].Base != 'd') return false;
            var l = word[0];
            if (l.Mark == 4)
            {
                l.Mark = 0;
                word[0] = l;
                Plainly(ch);
                return true;
            }
            l.Mark = 4;
            word[0] = l;
            return true;
        }

        private bool UAfterQ(int i)
        {
            return word[i].Base == 'u' && i > 0 && word[i - 1].Base == 'q';
        }

        // Telex 'w' / VNI '7' (râu) và '8' (trăng).
        private bool HornOrBreve(char ch, bool standalone, bool vniHorn = false, bool vniBreve = false)
        {
            bool vni = vniHorn || vniBreve;
            int target = -1;
            for (int i = word.Count - 1; i >= 0; i--)
            {
                char b = word[i].Base;
                bool ok = vni ? (vniBreve ? b == 'a' : (b == 'o' || b == 'u')) : (b == 'a' || b == 'o' || b == 'u');
                if (ok && !UAfterQ(i)) { target = i; break; }
            }
            if (target < 0)
            {
                if (standalone && !HasVowel())
                {
                    word.Add(new Letter { Base = 'u', Mark = 3, Upper = Char.IsUpper(ch) });
                    return true;
                }
                return false;
            }
            if (VowelAfter(target) && !vni && word[target].Base != 'u' && word[target].Base != 'o') return false;
            if (word[target].Base == 'o' && target > 0 && word[target - 1].Base == 'u' && !UAfterQ(target - 1))
            {
                var u = word[target - 1];
                var o = word[target];
                if (u.Mark == 3 && o.Mark == 3)
                {
                    u.Mark = 0; o.Mark = 0;
                    word[target - 1] = u; word[target] = o;
                    Plainly(ch);
                    return true;
                }
                u.Mark = 3; o.Mark = 3;
                word[target - 1] = u; word[target] = o;
                return true;
            }
            var l = word[target];
            int want = l.Base == 'a' ? 2 : 3;
            if (l.Mark == want)
            {
                if (word.Count == 1 && l.Base == 'u' && standalone) { word.Clear(); Plainly(ch); return true; }
                l.Mark = 0;
                word[target] = l;
                Plainly(ch);
                return true;
            }
            l.Mark = want;
            word[target] = l;
            return true;
        }
    }
}
