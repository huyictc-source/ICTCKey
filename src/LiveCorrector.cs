using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ICTCKey
{
    internal sealed class CorrectionResult
    {
        public string Original { get; private set; }
        public string Replacement { get; private set; }
        public string Reason { get; private set; }

        public CorrectionResult(string original, string replacement, string reason)
        {
            Original = original;
            Replacement = replacement;
            Reason = reason;
        }
    }

    // Lõi tự sửa lỗi chính tả tiếng Việt theo ngữ cảnh (đơn từ, cụm 2 từ, lặp từ) dùng chung cho InputHook & Proofreader.
    internal sealed class LiveCorrector
    {
        private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

        // Từ đơn chắc chắn sai chính tả tiếng Việt (không có từ đồng âm hợp lệ).
        public static readonly Dictionary<string, string> SingleWordRules = Pairs(
            "xữ", "xử",
            "sữ", "sử",
            "chuẫn", "chuẩn",
            "quyễt", "quyết",
            "chuyễn", "chuyển",
            "kiễm", "kiểm",
            "thễ", "thể",
            "chĩnh", "chỉnh",
            "duyêt", "duyệt",
            "nhiêm", "nhiệm",
            "quãn", "quản",
            "đãm", "đảm",
            "tỗng", "tổng",
            "phỗ", "phổ",
            "khão", "khảo",
            "thão", "thảo",
            "biễu", "biểu",
            "tiễu", "tiểu",
            "hiễu", "hiểu",
            "nhửng", "những",
            "củng", "cũng",
            "bãn", "bản",
            "tỗ", "tổ",
            "thũ", "thủ",
            "giãi", "giải",
            "nghỉa", "nghĩa",
            "diễn", "diễn",
            "diển", "diễn",
            "triễn", "triển",
            "khãi", "khải",
            "thẩm", "thẩm",
            "thẫm", "thẩm",
            "hiễn", "hiển",
            "thưc", "thực",
            "gữi", "gửi",
            "hòan", "hoàn",
            "khỏan", "khoản",
            "tòan", "toàn",
            "đòan", "đoàn",
            "ngòai", "ngoài",
            "họat", "hoạt",
            "thọai", "thoại",
            "lọai", "loại",
            "tọan", "toạn",
            "qủa", "quả",
            "qúa", "quá",
            "qúy", "quý",
            "qùy", "quỳ",
            "qũy", "quỹ",
            "qủa", "quả",
            "gìơ", "giờ",
            "gía", "giá",
            "gỉa", "giả",
            "gĩa", "giã",
            "gỉai", "giải",
            "gỉam", "giảm",
            "gỉang", "giảng",
            "gỉao", "giảo",
            "gĩưa", "giữa",
            "tỉên", "tiền"
        );

        // Cụm 2 từ sai chính tả phổ biến (sửa theo ngữ cảnh để tránh sửa nhầm từ hợp lệ).
        public static readonly Dictionary<string, string> TwoWordRules = Pairs(
            // Lỗi s/x, ch/tr, d/gi/r, dấu hỏi/ngã trong văn bản hành chính & đời sống
            "bổ xung", "bổ sung",
            "xữ lý", "xử lý",
            "sữ dụng", "sử dụng",
            "hổ trợ", "hỗ trợ",
            "kỷ thuật", "kỹ thuật",
            "kỷ năng", "kỹ năng",
            "kỷ sư", "kỹ sư",
            "sắp sếp", "sắp xếp",
            "sữ chữa", "sửa chữa",
            "sửa chửa", "sửa chữa",
            "quyễt định", "quyết định",
            "chuyễn đổi", "chuyển đổi",
            "thễ hiện", "thể hiện",
            "đề suất", "đề xuất",
            "sản suất", "sản xuất",
            "suất sắc", "xuất sắc",
            "suất hiện", "xuất hiện",
            "suất bản", "xuất bản",
            "suất khẩu", "xuất khẩu",
            "suất xứ", "xuất xứ",
            "kiễm tra", "kiểm tra",
            "thông tìn", "thông tin",
            "chuẫn bị", "chuẩn bị",
            "tài liêu", "tài liệu",
            "cở sở", "cơ sở",
            "cơ quang", "cơ quan",
            "chử ký", "chữ ký",
            "công vặn", "công văn",
            "trách nhiêm", "trách nhiệm",
            "tổ chứ", "tổ chức",
            "thực hiên", "thực hiện",
            "phê duyêt", "phê duyệt",
            "văn bãn", "văn bản",
            "trình bài", "trình bày",
            "điều chĩnh", "điều chỉnh",
            "chia sẽ", "chia sẻ",
            "san sẽ", "san sẻ",
            "sạch sẻ", "sạch sẽ",
            "chửa bệnh", "chữa bệnh",
            "dành giật", "giành giật",
            "tranh dành", "tranh giành",
            "chính muồi", "chín muồi",
            "chính chắn", "chín chắn",
            "bày học", "bài học",
            "bày viết", "bài viết",
            "bày toán", "bài toán",
            "bày báo", "bài báo",
            "lưu giử", "lưu giữ",
            "gìn giử", "gìn giữ",
            "giử gìn", "giữ gìn",
            "bảo đãm", "bảo đảm",
            "đãm bảo", "đảm bảo",
            "nhật ký", "nhật ký",
            "nghỉ lễ", "nghỉ lễ",
            "nghi lễ", "nghi lễ",
            "chẩn đoán", "chẩn đoán",
            "chuẩn đoán", "chẩn đoán",
            "sát nhập", "sáp nhập",
            "xát nhập", "sáp nhập",
            "tham quang", "tham quan",
            "thăm quang", "tham quan",
            "dư giả", "dư dả",
            "dư dã", "dư dả",
            "rảnh rổi", "rảnh rỗi",
            "rãnh rỗi", "rảnh rỗi",
            "bàn cãi", "bàn cãi",
            "bàn cải", "bàn cãi",
            "cải nhau", "cãi nhau",
            "bắt buộc", "bắt buộc",
            "bắt buột", "bắt buộc",
            "kết thúc", "kết thúc",
            "kết thút", "kết thúc",
            "phát triển", "phát triển",
            "phát triễn", "phát triển",
            "giải quyết", "giải quyết",
            "giãi quyết", "giải quyết",
            "quản lý", "quản lý",
            "quãn lý", "quản lý",
            "lãnh đạo", "lãnh đạo",
            "lảnh đạo", "lãnh đạo",
            "cán bộ", "cán bộ",
            "báo cáo", "báo cáo",
            "kế hoạch", "kế hoạch",
            "kế họach", "kế hoạch",
            "hoạt động", "hoạt động",
            "họat động", "hoạt động",
            "hoàn thành", "hoàn thành",
            "hòan thành", "hoàn thành",
            "đánh giá", "đánh giá",
            "đánh gía", "đánh giá",
            "phản ánh", "phản ánh",
            "phãn ánh", "phản ánh",
            "hướng dẫn", "hướng dẫn",
            "hướng dẩn", "hướng dẫn",
            "chỉ đạo", "chỉ đạo",
            "chĩ đạo", "chỉ đạo",
            "tổng hợp", "tổng hợp",
            "tỗng hợp", "tổng hợp",
            "nghiệm thu", "nghiệm thu",
            "nghiêm thu", "nghiệm thu",
            "quy định", "quy định",
            "qui định", "quy định",
            "quy trình", "quy trình",
            "qui trình", "quy trình",
            "quy chuẩn", "quy chuẩn",
            "qui chuẩn", "quy chuẩn",
            "quy hoạch", "quy hoạch",
            "qui hoạch", "quy hoạch",
            "thủ tục", "thủ tục",
            "thũ tục", "thủ tục",
            "nguyên tắc", "nguyên tắc",
            "nguyên tắt", "nguyên tắc",
            "mặc định", "mặc định",
            "mặt định", "mặc định",
            "mặc dù", "mặc dù",
            "mặt dù", "mặc dù",
            "sắc nét", "sắc nét",
            "xắc nét", "sắc nét",
            "sâu sắc", "sâu sắc",
            "sâu xắc", "sâu sắc",
            "sơ suất", "sơ suất",
            "sơ xuất", "sơ suất",
            "xơ suất", "sơ suất",
            "xúc tích", "súc tích",
            "súc tích", "súc tích",
            "sửu nhi", "sửu nhi",
            "giả thuyết", "giả thuyết",
            "giả thiết", "giả thiết",
            "khắc phục", "khắc phục",
            "khắt phục", "khắc phục",
            "nhắc nhở", "nhắc nhở",
            "nhắt nhở", "nhắc nhở",
            "bắt đầu", "bắt đầu",
            "bắc đầu", "bắt đầu",
            "kết nối", "kết nối",
            "nghỉ ngơi", "nghỉ ngơi",
            "nghĩ ngơi", "nghỉ ngơi",
            "suy nghĩ", "suy nghĩ",
            "suy nghỉ", "suy nghĩ",
            "ngã tư", "ngã tư",
            "ngả tư", "ngã tư",
            "ngã ba", "ngã ba",
            "ngả ba", "ngã ba",
            "đọc giả", "độc giả",
            "sát sao", "sát sao",
            "xát sao", "sát sao",
            "sẵn sàng", "sẵn sàng",
            "sẳn sàng", "sẵn sàng",
            "sãn sàng", "sẵn sàng",
            "hài hòa", "hài hòa",
            "hài hoà", "hài hoà",
            "dễ dàng", "dễ dàng",
            "dể dàng", "dễ dàng",
            "vững chắc", "vững chắc",
            "vửng chắc", "vững chắc",
            "chặt chẽ", "chặt chẽ",
            "chặt chẻ", "chặt chẽ",
            "rõ ràng", "rõ ràng",
            "rỏ ràng", "rõ ràng",
            "cụ thể", "cụ thể",
            "cụ thễ", "cụ thể",
            "trực tuyến", "trực tuyến",
            "trực tuyền", "trực tuyến",
            "dữ liệu", "dữ liệu",
            "dử liệu", "dữ liệu",
            "hệ thống", "hệ thống",
            "ứng dụng", "ứng dụng",
            "triển khai", "triển khai",
            "triễn khai", "triển khai",
            "nâng cấp", "nâng cấp",
            "bảo mật", "bảo mật",
            "bão mật", "bảo mật",
            "bảo trì", "bảo trì",
            "bão trì", "bảo trì",
            "xác nhận", "xác nhận",
            "sác nhận", "xác nhận",
            "xác thực", "xác thực",
            "sác thực", "xác thực",
            "chất lượng", "chất lượng",
            "chấc lượng", "chất lượng",
            "hiệu quả", "hiệu quả",
            "hiệu qủa", "hiệu quả",
            "tiến độ", "tiến độ",
            "nghị quyết", "nghị quyết",
            "nghị quyễt", "nghị quyết",
            "biên bản", "biên bản",
            "biên bãn", "biên bản",
            "tờ trình", "tờ trình",
            "thông báo", "thông báo",
            "quyết toán", "quyết toán",
            "quyễt toán", "quyết toán",
            "dự toán", "dự toán",
            "giải ngân", "giải ngân",
            "giãi ngân", "giải ngân",
            "đầu tư", "đầu tư",
            "hạ tầng", "hạ tầng",
            "chuyển giao", "chuyển giao",
            "chuyễn giao", "chuyển giao",
            "số hóa", "số hóa",
            "số hoá", "số hoá",
            "an toàn", "an toàn",
            "an tòan", "an toàn",
            "bảo vệ", "bảo vệ",
            "bão vệ", "bảo vệ",
            "khẩn trương", "khẩn trương",
            "khẫn trương", "khẩn trương",
            "nghiêm túc", "nghiêm túc",
            "phối hợp", "phối hợp",
            "đồng bộ", "đồng bộ",
            "cập nhật", "cập nhật",
            "cập nhập", "cập nhật"
        );

        // Chữ viết tắt khi chat (tắt mặc định, người dùng bật khi cần).
        public static readonly Dictionary<string, string> ChatShorthandRules = Pairs(
            "k", "không",
            "ko", "không",
            "khg", "không",
            "dc", "được",
            "đc", "được",
            "ng", "người",
            "nh", "nhiều",
            "ntn", "như thế nào",
            "vs", "với",
            "bt", "bình thường",
            "mn", "mọi người",
            "ae", "anh em",
            "ck", "chuyển khoản",
            "đt", "điện thoại",
            "sp", "sản phẩm",
            "nv", "nhân viên",
            "kh", "khách hàng",
            "cv", "công việc",
            "tg", "thời gian",
            "cty", "công ty",
            "vn", "Việt Nam"
        );

        // Từ láy hợp lệ — không bao giờ coi là lặp từ.
        public static readonly HashSet<string> Reduplications = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "từ", "dần", "ngày", "năm", "đều", "xanh", "đỏ", "trắng", "vàng", "cao", "thấp",
            "chậm", "nhanh", "nhẹ", "xa", "gần", "mãi", "rất", "thật", "lại", "rồi", "không",
            "luôn", "hay", "càng", "nhiều", "ít", "nhỏ", "to", "lớn", "vừa", "đúng", "khác",
            "từng", "mỗi", "người", "nhà", "nơi", "lớp", "đợt", "bước", "chút", "tí", "hơi",
            "đêm", "sáng", "chiều", "tối", "mưa", "gió", "sóng", "cười", "nói", "đi", "về"
        };

        private static Dictionary<string, string> Pairs(params string[] entries)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i + 1 < entries.Length; i += 2)
            {
                string key = entries[i], value = entries[i + 1];
                if (!String.Equals(key, value, StringComparison.OrdinalIgnoreCase) && !dict.ContainsKey(key))
                    dict[key] = value;
            }
            return dict;
        }

        // Kiểm tra & gợi ý sửa ngay khi người dùng vừa kết thúc một từ.
        // previousWord: từ ngay trước (cách nhau đúng 1 dấu cách), hoặc null nếu không có.
        public static CorrectionResult Check(string previousWord, string currentWord, InputSettings settings)
        {
            if (String.IsNullOrEmpty(currentWord) || settings == null) return null;
            string current = currentWord.Normalize(NormalizationForm.FormC);
            if (IsIgnored(current, settings)) return null;

            // 0. Chữ viết tắt khi chat (nếu người dùng bật).
            if (settings.ChatShorthand)
            {
                string chatExpanded;
                if (ChatShorthandRules.TryGetValue(current, out chatExpanded))
                    return new CorrectionResult(current, MatchCase(current, chatExpanded), "Gõ tắt chat");
            }

            if (!settings.AutoCorrect) return null;

            // 1. Ưu tiên quy tắc cá nhân do người dùng định nghĩa (cụm 2 từ rồi đến đơn từ).
            if (settings.CustomCorrections != null && settings.CustomCorrections.Count > 0)
            {
                if (!String.IsNullOrEmpty(previousWord))
                {
                    string pair = previousWord.Normalize(NormalizationForm.FormC) + " " + current;
                    string customPair;
                    if (TryGetIgnoreCase(settings.CustomCorrections, pair, out customPair))
                        return new CorrectionResult(pair, MatchCase(pair, customPair), "Tự sửa cá nhân");
                }
                string customSingle;
                if (TryGetIgnoreCase(settings.CustomCorrections, current, out customSingle))
                    return new CorrectionResult(current, MatchCase(current, customSingle), "Tự sửa cá nhân");
            }

            // 2. Sửa cụm 2 từ theo ngữ cảnh.
            if (settings.AutoCorrectSpelling && !String.IsNullOrEmpty(previousWord))
            {
                string prev = previousWord.Normalize(NormalizationForm.FormC);
                string pair = prev + " " + current;
                if (!IsIgnored(pair, settings))
                {
                    string fixedPair;
                    if (TwoWordRules.TryGetValue(pair, out fixedPair))
                        return new CorrectionResult(pair, MatchCase(pair, fixedPair), "Chính tả cụm từ");
                }
            }

            // 3. Sửa lặp từ ngẫu nhiên (ví dụ: "của của" → "của"), bỏ qua từ láy.
            if (settings.AutoCorrectRepeat && !String.IsNullOrEmpty(previousWord))
            {
                string prev = previousWord.Normalize(NormalizationForm.FormC);
                if (String.Equals(prev, current, StringComparison.OrdinalIgnoreCase) &&
                    current.Length >= 2 && !Reduplications.Contains(current) && !IsIgnored(current, settings))
                {
                    return new CorrectionResult(prev + " " + current, prev, "Lặp từ");
                }
            }

            // 4. Sửa đơn từ chắc chắn sai chính tả.
            if (settings.AutoCorrectSpelling)
            {
                string fixedWord;
                if (SingleWordRules.TryGetValue(current, out fixedWord))
                    return new CorrectionResult(current, MatchCase(current, fixedWord), "Chính tả");
            }

            return null;
        }

        private static bool TryGetIgnoreCase(Dictionary<string, string> dict, string key, out string value)
        {
            if (dict.TryGetValue(key, out value)) return true;
            foreach (var pair in dict)
            {
                if (String.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = pair.Value;
                    return true;
                }
            }
            value = null;
            return false;
        }

        private static bool IsIgnored(string text, InputSettings settings)
        {
            if (String.IsNullOrWhiteSpace(settings.IgnoredWords)) return false;
            foreach (string part in settings.IgnoredWords.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                if (String.Equals(part.Trim(), text, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Giữ nguyên kiểu viết hoa của bản gốc: chữ thường, Viết Hoa Đầu, Viết Hoa Từng Từ, hoặc CHỮ HOA.
        public static string MatchCase(string original, string replacement)
        {
            if (String.IsNullOrEmpty(original) || String.IsNullOrEmpty(replacement)) return replacement;
            if (original == original.ToUpper(Vietnamese) && original != original.ToLower(Vietnamese))
                return replacement.ToUpper(Vietnamese);

            var origWords = original.Split(' ');
            var repWords = replacement.Split(' ');
            if (origWords.Length == repWords.Length && origWords.Length > 1)
            {
                for (int i = 0; i < repWords.Length; i++)
                    repWords[i] = MatchSingleWordCase(origWords[i], repWords[i]);
                return String.Join(" ", repWords);
            }
            return MatchSingleWordCase(original, replacement);
        }

        private static string MatchSingleWordCase(string orig, string rep)
        {
            if (orig.Length == 0 || rep.Length == 0) return rep;
            if (orig == orig.ToUpper(Vietnamese) && orig != orig.ToLower(Vietnamese))
                return rep.ToUpper(Vietnamese);
            if (Char.IsUpper(orig[0]))
                return Char.ToUpper(rep[0], Vietnamese) + rep.Substring(1);
            return rep;
        }
    }
}
