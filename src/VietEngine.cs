using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ICTCKey
{
    internal enum InputMethod { Telex = 0, Vni = 1, SimpleTelex = 2, Viqr = 3 }
    internal enum SyllableState { Start, Initial, Nucleus, Final, Invalid }

    // Lõi bộ gõ tiếng Việt dùng Máy trạng thái hữu hạn (FSM) cho cấu trúc Âm đầu - Vần - Thanh điệu.
    // Hỗ trợ Telex, VNI, Telex đơn giản, VIQR; thuần logic, độ trễ < 0.05ms mỗi phím.
    internal sealed class VietEngine
    {
        private struct Letter
        {
            public char Base;   // chữ thường không dấu, hoặc chữ số/ký tự thường
            public int Mark;    // 0 không, 1 mũ (â ê ô), 2 trăng (ă), 3 râu (ơ ư), 4 gạch (đ)
            public bool Upper;
            public bool Quick;  // đã dùng gõ nhanh, không ghép tiếp
        }

        private const string Vowels = "aeiouy";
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

        // Từ tiếng Anh & lập trình phổ biến hay bị biến dạng khi gõ Telex/VNI (không trùng từ tiếng Việt thông dụng).
        private static readonly HashSet<string> SmartEnglishWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "text", "view", "window", "windows", "push", "pull", "fix", "file", "files", "save", "send", "word", "work", "works",
            "user", "users", "uses", "just", "port", "sort", "form", "from", "font", "left", "next", "exit", "edit", "init",
            "diff", "null", "true", "bool", "char", "void", "pass", "plus", "loop", "lock", "copy", "move", "your", "with",
            "when", "what", "where", "which", "while", "write", "world", "would", "could", "should", "click", "close", "cloud",
            "color", "count", "debug", "error", "event", "fetch", "field", "first", "focus", "frame", "group", "hello", "hover",
            "image", "index", "input", "issue", "label", "layer", "level", "local", "login", "match", "merge", "model", "mouse",
            "order", "other", "panel", "parse", "patch", "pixel", "place", "point", "power", "press", "print", "proxy", "query",
            "queue", "quick", "range", "react", "ready", "reset", "right", "route", "scale", "scope", "score", "share", "sheet",
            "shift", "short", "shown", "since", "slice", "slide", "small", "smart", "solid", "sound", "space", "speed", "split",
            "stack", "stage", "start", "state", "still", "stock", "store", "story", "style", "super", "table", "thank", "their",
            "there", "these", "thing", "think", "third", "those", "three", "throw", "title", "today", "token", "tools", "total",
            "touch", "trace", "track", "trade", "train", "trash", "treat", "trend", "trial", "trick", "trust", "truth", "under",
            "union", "unity", "until", "upper", "usage", "using", "usual", "valid", "value", "video", "visit", "voice", "watch",
            "water", "white", "whole", "whose", "width", "worry", "worse", "worst", "worth", "wrong", "wrote", "yield", "young"
        };

        private readonly List<Letter> word = new List<Letter>(16);
        private readonly StringBuilder raw = new StringBuilder(32);
        private int tone;
        private bool viqrEscape;

        public InputMethod Method = InputMethod.Telex;
        public bool ModernTone = true;
        public bool AllowFreeLetters;
        public bool FreeTone = true;
        public bool Decomposed;
        public bool QuickTelex;

        public string Raw { get { return raw.ToString(); } }
        public int Length { get { return raw.Length; } }
        public bool Empty { get { return raw.Length == 0; } }
        public string Shown { get; private set; }
        public SyllableState State { get; private set; }

        public VietEngine() { Shown = ""; State = SyllableState.Start; }

        public void Reset()
        {
            raw.Length = 0;
            word.Clear();
            tone = 0;
            viqrEscape = false;
            Shown = "";
            State = SyllableState.Start;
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

        // Xác định có nên khôi phục về chuỗi phím gốc (từ sai cấu trúc tiếng Việt hoặc từ tiếng Anh bị biến dạng).
        public bool ShouldRestoreRaw()
        {
            if (raw.Length == 0 || Shown == Raw) return false;
            if (SmartEnglishWords.Contains(Raw)) return true;
            return !IsValidSyllable();
        }

        private void Rebuild()
        {
            word.Clear();
            tone = 0;
            viqrEscape = false;
            for (int i = 0; i < raw.Length; i++) Apply(raw[i]);
            Shown = Render();
            State = EvaluateFsm();
        }

        // Máy trạng thái hữu hạn (FSM): Start → Initial → Nucleus → Final (hoặc Invalid).
        private SyllableState EvaluateFsm()
        {
            if (word.Count == 0) return SyllableState.Start;
            var init = new StringBuilder(4);
            var nuc = new StringBuilder(4);
            var fin = new StringBuilder(4);
            SyllableState state = SyllableState.Start;

            for (int i = 0; i < word.Count; i++)
            {
                char ch = Plain(word[i]);
                bool isV = IsVowelChar(ch);
                switch (state)
                {
                    case SyllableState.Start:
                        if (isV) { nuc.Append(ch); state = SyllableState.Nucleus; }
                        else { init.Append(ch); state = SyllableState.Initial; }
                        break;
                    case SyllableState.Initial:
                        if (isV)
                        {
                            // Xử lý âm đầu ghép "qu" và "gi" (khi theo sau là nguyên âm khác).
                            if (init.Length == 1 && init[0] == 'q' && ch == 'u')
                            {
                                init.Append('u');
                            }
                            else if (init.Length == 1 && init[0] == 'g' && ch == 'i' &&
                                i + 1 < word.Count && IsVowelChar(Plain(word[i + 1])))
                            {
                                init.Append('i');
                            }
                            else
                            {
                                nuc.Append(ch);
                                state = SyllableState.Nucleus;
                            }
                        }
                        else
                        {
                            init.Append(ch);
                            if (init.Length > 3) return SyllableState.Invalid;
                        }
                        break;
                    case SyllableState.Nucleus:
                        if (isV)
                        {
                            nuc.Append(ch);
                            if (nuc.Length > 3) return SyllableState.Invalid;
                        }
                        else
                        {
                            fin.Append(ch);
                            state = SyllableState.Final;
                        }
                        break;
                    case SyllableState.Final:
                        if (isV) return SyllableState.Invalid;
                        fin.Append(ch);
                        if (fin.Length > 2) return SyllableState.Invalid;
                        break;
                }
            }

            string initial = init.ToString();
            string nucleus = nuc.ToString();
            string final = fin.ToString();

            if (!Initials.Contains(initial)) return SyllableState.Invalid;
            if (state == SyllableState.Initial) return SyllableState.Initial;
            if (!Nuclei.Contains(nucleus) || !Finals.Contains(final)) return SyllableState.Invalid;

            // Quy tắc âm vị tiếng Việt: phụ âm tắc cuối (c, ch, p, t) chỉ đi với thanh sắc (1) hoặc nặng (5).
            if (tone != 0 && tone != 1 && tone != 5 &&
                (final == "c" || final == "ch" || final == "p" || final == "t"))
                return SyllableState.Invalid;

            // Quy tắc chính tả c/k, g/gh, ng/ngh trước e, ê, i, y.
            char firstNuc = nucleus[0];
            bool frontVowel = firstNuc == 'e' || firstNuc == 'ê' || firstNuc == 'i' || firstNuc == 'y';
            if ((initial == "gh" || initial == "ngh" || initial == "k") && !frontVowel)
                return SyllableState.Invalid;

            return state;
        }

        public bool IsValidSyllable()
        {
            return State != SyllableState.Invalid;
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
            var sb = new StringBuilder(word.Count + 4);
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

        // Vị trí nguyên âm mang dấu thanh theo quy tắc chính tả tiếng Việt (kiểu mới / kiểu cũ).
        private int ToneIndex()
        {
            var idx = new List<int>(4);
            for (int i = 0; i < word.Count; i++)
            {
                if (!IsVowel(word[i])) continue;
                if (word[i].Base == 'u' && i == 1 && word[0].Base == 'q' && i + 1 < word.Count && IsVowel(word[i + 1])) continue;
                if (word[i].Base == 'i' && i == 1 && word[0].Base == 'g' && i + 1 < word.Count && IsVowel(word[i + 1])) continue;
                idx.Add(i);
            }
            if (idx.Count == 0) return -1;
            if (idx.Count == 1) return idx[0];

            var marked = idx.Where(i => word[i].Mark != 0).ToList();
            if (marked.Count > 0) return marked[marked.Count - 1];
            if (idx.Count >= 3) return idx[1];

            bool closed = idx[idx.Count - 1] < word.Count - 1;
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
                if (ApplyVni(c, ch)) return;
            }
            else if (Method == InputMethod.Viqr)
            {
                if (ApplyViqr(c, ch)) return;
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

        private bool ApplyVni(char c, char ch)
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

        // Hỗ trợ chuẩn VIQR: ' (sắc), ` (huyền), ? (hỏi), ~ (ngã), . (nặng), ^ (mũ), ( (trăng), + (râu), dd (đ), \ (thoát).
        private bool ApplyViqr(char c, char ch)
        {
            if (viqrEscape) { viqrEscape = false; return false; }
            if (ch == '\\') { viqrEscape = true; return true; }
            switch (c)
            {
                case '\'': return Tone(1, ch);
                case '`': return Tone(2, ch);
                case '?': return Tone(3, ch);
                case '~': return Tone(4, ch);
                case '.': return Tone(5, ch);
                case '^': return Circumflex('*', ch);
                case '+': return HornOrBreve(ch, false, true);
                case '(': return HornOrBreve(ch, false, false, true);
                case 'd': return Stroke(ch);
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

        private bool Circumflex(char c, char ch)
        {
            int target = -1;
            for (int i = word.Count - 1; i >= 0; i--)
            {
                char b = word[i].Base;
                if (c == '*' ? (b == 'a' || b == 'e' || b == 'o') : b == c) { target = i; break; }
            }
            if (target < 0 || (!FreeTone && c != '*' && VowelAfter(target))) return false;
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

        private bool HornOrBreve(char ch, bool standalone, bool vniHorn = false, bool vniBreve = false)
        {
            bool vni = vniHorn || vniBreve;
            if (!vniBreve)
            {
                for (int i = word.Count - 1; i >= 1; i--)
                {
                    if (word[i].Base == 'o' && word[i - 1].Base == 'u' && !UAfterQ(i - 1))
                    {
                        var u = word[i - 1];
                        var o = word[i];
                        if (u.Mark == 3 && o.Mark == 3)
                        {
                            u.Mark = 0; o.Mark = 0;
                            word[i - 1] = u; word[i] = o;
                            Plainly(ch);
                            return true;
                        }
                        u.Mark = 3; o.Mark = 3;
                        word[i - 1] = u; word[i] = o;
                        return true;
                    }
                }
            }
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
