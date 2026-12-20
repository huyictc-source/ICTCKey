using System;
using System.Linq;
using ICTCKey;

internal static class ProofreaderChecks
{
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static TextSuggestion First(string text, string group)
    {
        var hit = Proofreader.Review(text).FirstOrDefault(item => item.Group == group);
        if (hit == null) throw new Exception("Không thấy nhóm \"" + group + "\" khi rà soát: " + text);
        return hit;
    }

    private static void Pair(string text, string group, string original, string replacement)
    {
        var hit = First(text, group);
        Require(hit.Original == original, "Gốc kỳ vọng \"" + original + "\" nhưng được \"" + hit.Original + "\".");
        Require(hit.Replacement == replacement, "Thay thế kỳ vọng \"" + replacement + "\" nhưng được \"" + hit.Replacement + "\".");
        Require(hit.Apply(text) == text.Substring(0, hit.Start) + replacement + text.Substring(hit.Start + original.Length),
            "Áp dụng gợi ý không đúng vị trí.");
    }

    private static int Count(string text, string group)
    {
        return Proofreader.Review(text).Count(item => item.Group == group);
    }

    public static void Main()
    {
        // Chính tả: cặp thông dụng và cặp hành chính.
        Pair("Cơ quan sữ dụng ngân sách.", "Chính tả", "sữ dụng", "sử dụng");
        Pair("Nhà nước ban hành qui trình mới.", "Chính tả", "qui trình", "quy trình");

        // Viết tắt: giữ chữ hoa như bảng quy tắc.
        Pair("ubnd huyện quyết định.", "Viết tắt", "ubnd", "UBND");

        // Diễn đạt: rút gọn cụm rườm rà.
        Pair("Đơn vị tiến hành kiểm tra công trình.", "Diễn đạt", "tiến hành kiểm tra", "kiểm tra");

        // Từ lặp: từ lặp không thuộc danh sách từ láy.
        Pair("Văn bản bản đã được duyệt.", "Từ lặp", "bản bản", "bản");

        // Dấu câu: khoảng trắng trước dấu phẩy bị bỏ.
        var mark = First("Hôm nay , trời nắng.", "Dấu câu");
        Require(mark.Replacement == "", "Khoảng trắng trước dấu câu phải bị bỏ.");

        // Dấu câu: thiếu khoảng trắng sau dấu câu.
        Pair("Trời nắng,nóng.", "Dấu câu", ",", ", ");

        // Khoảng trắng: hai khoảng trắng liền nhau được gộp.
        Pair("Đơn vị  báo cáo.", "Khoảng trắng", "  ", " ");

        // Số thập phân và địa chỉ web không bị gắn cờ.
        Require(Count("Giá trị 3,14 và trang https://example.com/a ,b", "Khoảng trắng") == 0,
            "Số thập phân hoặc liên kết không được coi là lỗi.");
        Require(Proofreader.Review("Văn bản đã được kiểm tra.").Count == 0,
            "Câu đúng vẫn bị gắn cờ.");

        // Nhiều lỗi cùng lúc: mỗi nhóm có ít nhất một gợi ý.
        var all = Proofreader.Review("ubnd huyện sữ dụng quỹ ,còn thiếu.");
        Require(all.Count(item => item.Group == "Viết tắt") >= 1, "Thiếu gợi ý Viết tắt khi nhiều lỗi.");
        Require(all.Count(item => item.Group == "Chính tả") >= 1, "Thiếu gợi ý Chính tả khi nhiều lỗi.");
        Require(all.Count(item => item.Group == "Dấu câu") >= 1, "Thiếu gợi ý Dấu câu khi nhiều lỗi.");

        Console.WriteLine("Chính tả, diễn đạt, viết tắt, từ lặp và dấu câu checks passed.");
    }
}
