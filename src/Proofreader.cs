using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace ICTCKey
{
    internal sealed class TextSuggestion
    {
        public int Start { get; private set; }
        public string Original { get; private set; }
        public string Replacement { get; private set; }
        public string Group { get; private set; }
        public string Reason { get; private set; }

        public TextSuggestion(Match match, string replacement, string group, string reason)
        {
            Start = match.Index;
            Original = match.Value;
            Replacement = replacement;
            Group = group;
            Reason = reason;
        }

        public string Apply(string text)
        {
            return text.Substring(0, Start) + Replacement + text.Substring(Start + Original.Length);
        }
    }

    internal static class Proofreader
    {
        private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        private const string WordLetter = @"[\p{L}\p{M}]";
        private const string WordCharacter = @"[\p{L}\p{M}\p{N}_]";
        private const RegexOptions IgnoreCase = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private static readonly Regex ProtectedText = new Regex(
            @"https?://[^\s<>]+|www\.[^\s<>]+|[\w.!#$%&'*+/=?^_`{|}~\-]+@[\w.-]+\.[a-z]{2,}|\b\d+[.,]\d+", IgnoreCase);
        private static readonly Rule Spelling = new Rule("Chính tả", "Kiểm tra cách viết của cụm từ.",
            Pairs(
                "bổ xung", "bổ sung",
                "xữ lý", "xử lý",
                "sữ dụng", "sử dụng",
                "hổ trợ", "hỗ trợ",
                "kỷ thuật", "kỹ thuật",
                "sắp sếp", "sắp xếp",
                "sữ chữa", "sửa chữa",
                "quyễt định", "quyết định",
                "chuyễn đổi", "chuyển đổi",
                "thễ hiện", "thể hiện",
                "đề suất", "đề xuất",
                "kiễm tra", "kiểm tra",
                "thông tìn", "thông tin",
                "chuẫn bị", "chuẩn bị",
                "tài liêu", "tài liệu",
                "cở sở", "cơ sở",
                "chử ký", "chữ ký",
                "công vặn", "công văn",
                "trách nhiêm", "trách nhiệm",
                "tổ chứ", "tổ chức",
                "thực hiên", "thực hiện",
                "phê duyêt", "phê duyệt",
                "văn bãn", "văn bản",
                "trình bài", "trình bày",
                "điều chĩnh", "điều chỉnh",
                // Thêm: lỗi phổ biến trong văn bản hành chính
                "tham mưu đề xuất", "tham mưu, đề xuất",
                "tổng hợp báo cáo", "tổng hợp, báo cáo",
                "hội đông", "hội đồng",
                "ủy ban nhân dân tỉnh", "Ủy ban nhân dân tỉnh",
                "ubnd tỉnh", "UBND tỉnh",
                "ubnd huyện", "UBND huyện",
                "ubnd xã", "UBND xã",
                "hđnd tỉnh", "HĐND tỉnh",
                "căn cứ theo", "căn cứ",
                "theo qui định", "theo quy định",
                "qui trình", "quy trình",
                "qui chế", "quy chế",
                "qui hoạch", "quy hoạch",
                "qui phạm", "quy phạm",
                "nghị quyêt", "nghị quyết",
                "chỉ thị số", "Chỉ thị số",
                "nghị định số", "Nghị định số",
                "thông tư số", "Thông tư số",
                "quyết định số", "Quyết định số",
                "công văn số", "Công văn số"));

        private static readonly Rule Style = new Rule("Diễn đạt", "Có thể dùng cách viết ngắn hơn nếu hợp ngữ cảnh.",
            Pairs(
                "nguyên nhân là do", "nguyên nhân là",
                "phối hợp cùng với", "phối hợp với",
                "nhằm mục đích để", "để",
                "do vậy cho nên", "do vậy",
                "để nhằm", "để",
                "một cách có hiệu quả", "hiệu quả",
                "trong khoảng thời gian từ", "từ",
                "lặp lại một lần nữa", "lặp lại",
                "có thể có khả năng", "có thể",
                "mang tính chất", "mang tính",
                "tiến hành thực hiện", "thực hiện",
                "hoàn toàn đầy đủ", "đầy đủ",
                "tiến hành kiểm tra", "kiểm tra",
                "tiến hành rà soát", "rà soát",
                "tiến hành đánh giá", "đánh giá",
                "nhằm để", "để",
                "cũng như là", "cũng như",
                "theo như", "theo",
                "do bởi vì", "vì",
                "nhân dịp này", "",
                "xin trân trọng cảm ơn", "trân trọng cảm ơn",
                "rất mong nhận được sự quan tâm", "mong nhận được sự quan tâm",
                // Thêm: lối viết rườm rà phổ biến
                "chúng ta cần phải", "cần",
                "thực sự là", "là",
                "đã từng", "đã",
                "sẽ còn tiếp tục", "sẽ tiếp tục",
                "đang trong quá trình", "đang",
                "tiến hành lập", "lập",
                "tiến hành xây dựng", "xây dựng",
                "tiến hành triển khai", "triển khai",
                "nhằm mục đích", "nhằm",
                "mang lại hiệu quả cao", "mang lại hiệu quả",
                "phát huy tốt", "phát huy",
                "cần thiết phải", "cần",
                "bắt buộc phải", "phải",
                "toàn thể cán bộ công chức viên chức", "cán bộ, công chức, viên chức",
                "cán bộ công chức viên chức", "cán bộ, công chức, viên chức"));

        private static readonly Rule Abbreviation = new Rule("Viết tắt", "Viết tắt thường dùng trong văn bản hành chính.",
            Pairs(
                "ubnd", "UBND",
                "hđnd", "HĐND",
                "mttq", "MTTQ",
                "bql", "BQL",
                "bch", "BCH",
                "bdt", "BĐT",
                "ktxh", "KT-XH",
                "ptnt", "PTNT",
                "cntt", "CNTT",
                "gddt", "GD&ĐT",
                "khcn", "KH&CN",
                "ttcp", "TTCP",
                "btttt", "BTTTT",
                "vp ubnd", "VP UBND",
                "nq tw", "NQ TW",
                "cv so", "CV số",
                "qd so", "QĐ số",
                "tt so", "TT số"));

        private static readonly Regex Repeated = new Regex(
            @"(?<!" + WordCharacter + @")(?<word>" + WordLetter + @"+)[ \t]+\k<word>(?!" + WordCharacter + ")", IgnoreCase);
        private static readonly HashSet<string> Reduplications = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "từ", "dần", "ngày", "năm", "đều", "xanh", "đỏ", "trắng", "vàng", "cao", "thấp",
            "chậm", "nhanh", "nhẹ", "xa", "gần", "mãi", "rất", "thật", "lại", "rồi", "không"
        };
        private static readonly Regex SpaceBeforeMark = new Regex(@"(?<=" + WordLetter + @")[ \t]+(?=[,;:!?\u2026])");
        private static readonly Regex MissingSpace = new Regex(@"(?<=" + WordLetter + @"[ \t]*)[,;!?](?=" + WordLetter + ")");

        private static readonly Regex DoubleSpace = new Regex(@"(?<=\S)[ ]{2,}(?=\S)");

        public static List<TextSuggestion> Review(string text)
        {
            var protectedMatches = ProtectedText.Matches(text).Cast<Match>().ToList();
            var suggestions = new List<TextSuggestion>();
            foreach (var suggestion in Spelling.Find(text).Concat(Style.Find(text)).Concat(Abbreviation.Find(text)))
                suggestions.Add(suggestion);
            foreach (Match match in Repeated.Matches(text))
            {
                string word = match.Groups["word"].Value;
                if (!Reduplications.Contains(word))
                    suggestions.Add(new TextSuggestion(match, word, "Từ lặp", "Kiểm tra xem từ này có bị lặp khi nhập văn bản."));
            }
            foreach (Match match in SpaceBeforeMark.Matches(text))
                suggestions.Add(new TextSuggestion(match, "", "Dấu câu", "Bỏ khoảng trắng trước dấu câu."));
            foreach (Match match in DoubleSpace.Matches(text))
                suggestions.Add(new TextSuggestion(match, " ", "Khoảng trắng", "Gộp nhiều khoảng trắng liên tiếp thành một."));
            foreach (Match match in MissingSpace.Matches(text))
                suggestions.Add(new TextSuggestion(match, match.Value + " ", "Dấu câu", "Thêm khoảng trắng sau dấu câu."));

            int protectedIndex = 0;
            var result = new List<TextSuggestion>();
            foreach (var suggestion in suggestions.OrderBy(item => item.Start))
            {
                while (protectedIndex < protectedMatches.Count &&
                    protectedMatches[protectedIndex].Index + protectedMatches[protectedIndex].Length <= suggestion.Start)
                    protectedIndex++;
                if (protectedIndex == protectedMatches.Count ||
                    protectedMatches[protectedIndex].Index >= suggestion.Start + suggestion.Original.Length)
                    result.Add(suggestion);
            }
            return result;
        }

        private static Dictionary<string, string> Pairs(params string[] entries)
        {
            var pairs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < entries.Length; i += 2) pairs.Add(entries[i], entries[i + 1]);
            return pairs;
        }

        private sealed class Rule
        {
            private readonly Regex pattern;
            private readonly Dictionary<string, string> replacements;
            private readonly string group;
            private readonly string reason;

            public Rule(string group, string reason, Dictionary<string, string> replacements)
            {
                this.group = group;
                this.reason = reason;
                this.replacements = replacements;
                string choices = String.Join("|", replacements.Keys.OrderByDescending(key => key.Length)
                    .Select(key => Regex.Escape(key).Replace(@"\ ", @"[ \t]+")));
                pattern = new Regex("(?<!" + WordCharacter + ")(?:" + choices + ")(?!" + WordCharacter + ")", IgnoreCase);
            }

            public IEnumerable<TextSuggestion> Find(string text)
            {
                foreach (Match match in pattern.Matches(text))
                {
                    string replacement = replacements[Regex.Replace(match.Value, @"[ \t]+", " ")];
                    if (match.Value == match.Value.ToUpper(Vietnamese))
                        replacement = replacement.ToUpper(Vietnamese);
                    else if (Char.IsUpper(match.Value[0]))
                        replacement = Char.ToUpper(replacement[0], Vietnamese) + replacement.Substring(1);
                    yield return new TextSuggestion(match, replacement, group, reason);
                }
            }
        }
    }
}
