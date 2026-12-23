using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ICTCKey
{
    internal sealed class ReleaseInfo
    {
        public string VersionText { get; set; }
        public string Tag { get; set; }
        public string Notes { get; set; }
        public string PageUrl { get; set; }
        public string InstallerUrl { get; set; }
        public string InstallerName { get; set; }
        public string Sha512 { get; set; }
        public long Size { get; set; }
        public bool IsNewer { get; set; }
    }

    // Kiểm tra cập nhật qua HTTPS latest.json, so sánh SemVer, tải có tiến trình %, bắt buộc xác thực SHA-512 (Base64).
    internal static class Updater
    {
        public const string Repo = "huyictc-source/ICTCKey";
        public const string ReleasesUrl = "https://github.com/" + Repo + "/releases";
        public const string ManifestUrl = "https://github.com/" + Repo + "/releases/latest/download/latest.json";

        static Updater()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { }
        }

        public static string CurrentVersionText
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor + "." + Math.Max(0, v.Build);
            }
        }

        // So sánh chuẩn SemVer (hỗ trợ tiền tố 'v' và hậu tố prerelease như 1.2.0-beta.1 < 1.2.0).
        public static int CompareSemVer(string a, string b)
        {
            int[] pa, pb;
            string preA, preB;
            if (!TryParseSemVer(a, out pa, out preA) || !TryParseSemVer(b, out pb, out preB))
                return 0;
            for (int i = 0; i < 3; i++)
            {
                if (pa[i] != pb[i]) return pa[i].CompareTo(pb[i]);
            }
            bool aPre = !String.IsNullOrEmpty(preA), bPre = !String.IsNullOrEmpty(preB);
            if (!aPre && !bPre) return 0;
            if (!aPre && bPre) return 1;  // bản chính thức > bản thử nghiệm
            if (aPre && !bPre) return -1;
            return String.Compare(preA, preB, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryParseSemVer(string raw, out int[] parts, out string prerelease)
        {
            parts = new[] { 0, 0, 0 };
            prerelease = "";
            if (String.IsNullOrWhiteSpace(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            int plus = s.IndexOf('+');
            if (plus >= 0) s = s.Substring(0, plus);
            int dash = s.IndexOf('-');
            if (dash >= 0)
            {
                prerelease = s.Substring(dash + 1);
                s = s.Substring(0, dash);
            }
            string[] segs = s.Split('.');
            if (segs.Length < 2 || segs.Length > 4) return false;
            for (int i = 0; i < Math.Min(3, segs.Length); i++)
            {
                int val;
                if (!Int32.TryParse(segs[i], out val) || val < 0) return false;
                parts[i] = val;
            }
            return true;
        }

        public static string ComputeSha512Base64(string filePath)
        {
            using (var sha = SHA512.Create())
            using (var stream = File.OpenRead(filePath))
                return Convert.ToBase64String(sha.ComputeHash(stream));
        }

        public static bool VerifySha512(string filePath, string expectedBase64)
        {
            if (String.IsNullOrWhiteSpace(expectedBase64) || !File.Exists(filePath)) return false;
            string actual = ComputeSha512Base64(filePath);
            return FixedTimeEquals(actual, expectedBase64.Trim());
        }

        private static bool FixedTimeEquals(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        public static Task<ReleaseInfo> CheckAsync()
        {
            return Task.Run(() => CheckFromManifest(ManifestUrl));
        }

        public static ReleaseInfo CheckFromManifest(string manifestUrl)
        {
            EnsureHttps(manifestUrl);
            var request = (HttpWebRequest)WebRequest.Create(manifestUrl);
            request.UserAgent = "ICTCKey/" + CurrentVersionText;
            request.Accept = "application/json";
            request.Timeout = 10000;
            request.ReadWriteTimeout = 10000;

            string body;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    body = reader.ReadToEnd();
            }
            catch (WebException ex)
            {
                var http = ex.Response as HttpWebResponse;
                if (http != null && http.StatusCode == HttpStatusCode.NotFound)
                    throw new InvalidOperationException("Chưa có manifest cập nhật (latest.json) trên GitHub Releases.");
                throw new InvalidOperationException("Không kết nối được máy chủ cập nhật: " + ex.Message);
            }

            return ParseManifest(body, CurrentVersionText);
        }

        public static ReleaseInfo ParseManifest(string jsonText, string currentVersion)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 }
                .Deserialize<Dictionary<string, object>>(jsonText);
            if (json == null || !json.ContainsKey("version"))
                throw new InvalidDataException("Manifest latest.json thiếu trường version.");

            string ver = ReadString(json, "version");
            int[] dummy; string pre;
            if (!TryParseSemVer(ver, out dummy, out pre))
                throw new InvalidDataException("Phiên bản trong latest.json không hợp lệ: " + ver);

            string tag = ReadString(json, "tag");
            if (tag.Length == 0) tag = "v" + ver;

            string installerUrl = ReadString(json, "installerUrl");
            if (installerUrl.Length > 0) EnsureHttps(installerUrl);
            string pageUrl = ReadString(json, "releasePage");
            if (pageUrl.Length == 0) pageUrl = ReleasesUrl;
            else EnsureHttps(pageUrl);

            long size = 0;
            if (json.ContainsKey("size") && json["size"] != null)
                Int64.TryParse(json["size"].ToString(), out size);

            return new ReleaseInfo
            {
                VersionText = ver,
                Tag = tag,
                Notes = ReadString(json, "notes"),
                PageUrl = pageUrl,
                InstallerName = ReadString(json, "installerName"),
                InstallerUrl = installerUrl,
                Sha512 = ReadString(json, "sha512"),
                Size = size,
                IsNewer = CompareSemVer(ver, currentVersion) > 0
            };
        }

        // Tải bộ cài đặt (bắt buộc HTTPS), báo tiến trình 0..100%, bắt buộc kiểm tra SHA-512 (Base64) trước khi cho phép cài.
        public static Task<string> DownloadAndVerifyAsync(ReleaseInfo info, Action<int> onProgress)
        {
            return Task.Run(() =>
            {
                if (info == null || String.IsNullOrEmpty(info.InstallerUrl))
                    throw new InvalidOperationException("Không tìm thấy đường dẫn bộ cài đặt (.exe) trong manifest.");
                if (String.IsNullOrWhiteSpace(info.Sha512))
                    throw new InvalidDataException("Manifest cập nhật thiếu mã băm SHA-512 — từ chối cài đặt để bảo vệ an toàn.");
                EnsureHttps(info.InstallerUrl);

                string dir = Path.Combine(Path.GetTempPath(), "ICTCKey-Update");
                Directory.CreateDirectory(dir);
                string fileName = Path.GetFileName(String.IsNullOrEmpty(info.InstallerName) ? "ICTCKey-Setup.exe" : info.InstallerName);
                string target = Path.Combine(dir, fileName);
                string temp = target + ".part";

                var request = (HttpWebRequest)WebRequest.Create(info.InstallerUrl);
                request.UserAgent = "ICTCKey/" + CurrentVersionText;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;

                try
                {
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var stream = response.GetResponseStream())
                    using (var output = File.Create(temp))
                    {
                        long totalExpected = response.ContentLength > 0 ? response.ContentLength : info.Size;
                        var buffer = new byte[16384];
                        int read;
                        long downloaded = 0;
                        int lastPct = -1;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            downloaded += read;
                            if (downloaded > 60 * 1024 * 1024)
                                throw new InvalidDataException("Tệp cài đặt vượt giới hạn 60 MB.");
                            output.Write(buffer, 0, read);
                            if (totalExpected > 0 && onProgress != null)
                            {
                                int pct = (int)Math.Min(100, downloaded * 100 / totalExpected);
                                if (pct != lastPct) { lastPct = pct; onProgress(pct); }
                            }
                        }
                    }

                    // Kiểm tra chữ ký đầu tệp PE ("MZ") và xác thực SHA-512 (Base64).
                    var header = new byte[2];
                    using (var fs = File.OpenRead(temp))
                    {
                        if (fs.Read(header, 0, 2) != 2 || header[0] != 0x4D || header[1] != 0x5A)
                            throw new InvalidDataException("Tệp tải về không phải bộ cài đặt Windows hợp lệ.");
                    }
                    if (!VerifySha512(temp, info.Sha512))
                        throw new InvalidDataException("Xác thực SHA-512 thất bại! Tệp tải về bị hỏng hoặc không khớp manifest.");

                    if (File.Exists(target)) File.Delete(target);
                    File.Move(temp, target);
                    if (onProgress != null) onProgress(100);
                    return target;
                }
                catch
                {
                    try { if (File.Exists(temp)) File.Delete(temp); } catch (Exception) { }
                    throw;
                }
            });
        }

        // Chạy bộ cài Inno Setup im lặng: tự đóng app cũ, cài đè giữ dữ liệu và tự mở lại bản mới.
        public static void LaunchSilentUpgrade(string installerPath)
        {
            Process.Start(new ProcessStartInfo(installerPath, "/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
            {
                UseShellExecute = true
            });
        }

        private static void EnsureHttps(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps)
                throw new InvalidOperationException("URL cập nhật bắt buộc phải dùng HTTPS.");
        }

        private static string ReadString(Dictionary<string, object> dict, string key)
        {
            object val;
            return dict.TryGetValue(key, out val) && val != null ? val.ToString().Trim() : "";
        }
    }
}
