using System;
using System.Globalization;
using System.Text;

namespace ICTCKey
{
    // Chuyển đổi văn bản tiếng Việt: dựng sẵn/tổ hợp, bỏ dấu, đổi kiểu chữ.
    internal static class TextConverter
    {
        public static readonly string[] Modes =
        {
            "Unicode dựng sẵn", "Unicode tổ hợp", "Bỏ dấu tiếng Việt",
            "CHỮ HOA", "chữ thường", "Viết Hoa Chữ Cái Đầu", "Viết hoa chữ cái đầu câu"
        };

        private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

        public static string Convert(string text, int mode)
        {
            if (String.IsNullOrEmpty(text)) return "";
            switch (mode)
            {
                case 0: return text.Normalize(NormalizationForm.FormC);
                case 1: return text.Normalize(NormalizationForm.FormD);
                case 2: return StripMarks(text);
                case 3: return text.Normalize(NormalizationForm.FormC).ToUpper(Vietnamese);
                case 4: return text.Normalize(NormalizationForm.FormC).ToLower(Vietnamese);
                case 5: return Title(text);
                case 6: return Sentences(text);
            }
            return text;
        }

        public static string StripMarks(string text)
        {
            var result = new StringBuilder(text.Length);
            foreach (char c in text.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                result.Append(c == 'đ' ? 'd' : c == 'Đ' ? 'D' : c);
            }
            return result.ToString().Normalize(NormalizationForm.FormC);
        }

        private static string Title(string text)
        {
            string lower = text.Normalize(NormalizationForm.FormC).ToLower(Vietnamese);
            var result = new StringBuilder(lower.Length);
            bool start = true;
            foreach (char c in lower)
            {
                result.Append(start && Char.IsLetter(c) ? Char.ToUpper(c, Vietnamese) : c);
                start = !Char.IsLetterOrDigit(c) && c != '\'' && c != '’';
            }
            return result.ToString();
        }

        private static string Sentences(string text)
        {
            string lower = text.Normalize(NormalizationForm.FormC).ToLower(Vietnamese);
            var result = new StringBuilder(lower.Length);
            bool start = true;
            foreach (char c in lower)
            {
                if (start && Char.IsLetter(c)) { result.Append(Char.ToUpper(c, Vietnamese)); start = false; continue; }
                result.Append(c);
                if (c == '.' || c == '!' || c == '?' || c == '\n') start = true;
                else if (Char.IsLetterOrDigit(c)) start = false;
            }
            return result.ToString();
        }
    }
}
