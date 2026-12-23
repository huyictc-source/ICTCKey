using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace ICTCKey
{
    // Kiểm tra xung đột bộ gõ khác, bố cục bàn phím Windows và ghi nhật ký kỹ thuật an toàn riêng tư.
    internal static class Diagnostics
    {
        private const long MaxLogBytes = 512 * 1024;
        private static readonly object Sync = new object();

        public static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ICTC", "ICTCKey", "diag.log");

        private static readonly HashSet<string> RivalProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "UniKeyNT", "UniKey", "EVKey64", "EVKey32", "EVKey", "OpenKey64", "OpenKey32", "OpenKey",
            "GoTiengViet", "VKeyClassic", "VKey", "VKeyLite", "DotNetKey", "ngosen-tray"
        };

        public static List<string> FindRunningRivals()
        {
            var found = new List<string>();
            try
            {
                foreach (var proc in Process.GetProcesses())
                {
                    try
                    {
                        if (RivalProcesses.Contains(proc.ProcessName) &&
                            !found.Contains(proc.ProcessName, StringComparer.OrdinalIgnoreCase))
                            found.Add(proc.ProcessName);
                    }
                    catch (Exception) { }
                    finally { proc.Dispose(); }
                }
            }
            catch (Exception) { }
            return found;
        }

        public static bool HasWindowsVietnameseKeyboard()
        {
            try
            {
                foreach (InputLanguage lang in InputLanguage.InstalledInputLanguages)
                {
                    // 0x042A = Vietnamese (Vietnam) keyboard layout (có thể biến phím số 1-4 thành ă â ê ô).
                    if (lang.Culture != null && lang.Culture.LCID == 0x042A) return true;
                }
            }
            catch (Exception) { }
            return false;
        }

        public static bool IsElevated()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch (Exception) { return false; }
        }

        // Chỉ ghi sự kiện hệ thống và bộ đếm — TUYỆT ĐỐI KHÔNG ghi ký tự, từ gõ, gõ tắt hay clipboard.
        public static void Log(bool enabled, string category, string detail)
        {
            if (!enabled) return;
            try
            {
                lock (Sync)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    if (File.Exists(LogPath) && new FileInfo(LogPath).Length > MaxLogBytes)
                    {
                        string old = LogPath + ".old";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(LogPath, old);
                    }
                    string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + category + "] " + detail + Environment.NewLine;
                    File.AppendAllText(LogPath, line, Encoding.UTF8);
                }
            }
            catch (Exception) { }
        }

        public static string BuildReport(Core core)
        {
            var sb = new StringBuilder();
            Version ver = Assembly.GetExecutingAssembly().GetName().Version;
            var s = core.Settings;
            var rivals = FindRunningRivals();
            bool winVi = HasWindowsVietnameseKeyboard();
            string[] methods = { "Telex", "VNI", "Telex đơn giản", "VIQR" };

            sb.AppendLine("=== BÁO CÁO KIỂM TRA MÁY — ICTC KEY " + ver.Major + "." + ver.Minor + "." + ver.Build + " ===");
            sb.AppendLine("Hệ điều hành: " + Environment.OSVersion + (Environment.Is64BitOperatingSystem ? " (x64)" : " (x86)"));
            sb.AppendLine("Quyền chạy: " + (IsElevated() ? "Quản trị viên (Admin)" : "Người dùng thường (không gõ được trong cửa sổ Admin)"));
            sb.AppendLine("Trạng thái hook: " + (core.Running ? "Đang hoạt động" : "Đang tắt") + " | Chế độ: " + (core.Hook.Vietnamese ? "Tiếng Việt" : "Tiếng Anh"));
            sb.AppendLine("Kiểu gõ: " + methods[Math.Max(0, Math.Min(3, s.Method))] + " | Bảng mã: " + (s.Decomposed ? "Unicode tổ hợp" : "Unicode dựng sẵn"));
            sb.AppendLine("Tùy chọn: Kiểu mới=" + s.ModernTone + ", Đặt dấu tự do=" + s.FreeTone + ", Chính tả=" + s.SpellCheck +
                ", Tự sửa=" + s.AutoCorrect + ", Khôi phục=" + s.SpellRestore + ", 2×Space=" + s.DoubleSpacePeriod + ", Gõ tắt chat=" + s.ChatShorthand);
            sb.AppendLine("Phiên hiện tại: Đã tự sửa " + core.Hook.FixedCount + " lỗi | Đã tự học bỏ qua " + core.Hook.LearnedIgnoredCount + " từ");
            sb.AppendLine("Gõ tắt: " + s.Macros.Count + " mục | Quy tắc cá nhân: " + s.CustomCorrections.Count + " mục");
            sb.AppendLine();
            sb.AppendLine("--- KIỂM TRA XUNG ĐỘT ---");
            sb.AppendLine(rivals.Count == 0
                ? "✓ Không phát hiện bộ gõ tiếng Việt nào khác đang chạy nền."
                : "⚠ Đang có bộ gõ khác chạy nền: " + String.Join(", ", rivals) + " (nên thoát để tránh xung đột phím).");
            sb.AppendLine(winVi
                ? "⚠ Windows đang bật sẵn bàn phím tiếng Việt (0x042A) — có thể gây xung đột hàng phím số hoặc dấu."
                : "✓ Không phát hiện bàn phím tiếng Việt mặc định của Windows gây xung đột.");
            return sb.ToString();
        }
    }
}
