using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ICTCKey
{
    internal sealed class ReleaseInfo
    {
        public Version Version { get; set; }
        public string Tag { get; set; }
        public string Notes { get; set; }
        public string PageUrl { get; set; }
        public string InstallerUrl { get; set; }
        public string InstallerName { get; set; }
        public bool IsNewer { get; set; }
    }

    // Kiểm tra, tải và cài đặt phiên bản mới từ GitHub Releases (huyictc-source/ICTCKey).
    internal static class Updater
    {
        public const string Repo = "huyictc-source/ICTCKey";
        public const string ReleasesUrl = "https://github.com/" + Repo + "/releases";
        private const string LatestApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";

        static Updater()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { }
        }

        public static Version CurrentVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
            }
        }

        public static Task<ReleaseInfo> CheckAsync()
        {
            return Task.Run(() => Check());
        }

        private static ReleaseInfo Check()
        {
            var request = (HttpWebRequest)WebRequest.Create(LatestApiUrl);
            request.UserAgent = "ICTCKey/" + CurrentVersion;
            request.Accept = "application/vnd.github+json";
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
                    throw new InvalidOperationException("Chưa có bản phát hành nào trên GitHub.");
                throw new InvalidOperationException("Không kết nối được GitHub để kiểm tra cập nhật: " + ex.Message);
            }

            var json = new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024 }
                .Deserialize<Dictionary<string, object>>(body);
            if (json == null || !json.ContainsKey("tag_name"))
                throw new InvalidOperationException("Phản hồi từ GitHub không hợp lệ.");

            string tag = (json["tag_name"] ?? "").ToString().Trim();
            Version remote = ParseVersion(tag);
            if (remote == null)
                throw new InvalidOperationException("Không đọc được số phiên bản từ thẻ: " + tag);

            var info = new ReleaseInfo
            {
                Tag = tag,
                Version = remote,
                Notes = (json.ContainsKey("body") ? (json["body"] ?? "").ToString() : "").Trim(),
                PageUrl = json.ContainsKey("html_url") ? (json["html_url"] ?? ReleasesUrl).ToString() : ReleasesUrl,
                IsNewer = remote > CurrentVersion
            };

            var assets = json.ContainsKey("assets") ? json["assets"] as object[] : null;
            if (assets != null)
            {
                foreach (object item in assets)
                {
                    var asset = item as Dictionary<string, object>;
                    if (asset == null) continue;
                    string name = (asset.ContainsKey("name") ? asset["name"] : "").ToString();
                    string url = (asset.ContainsKey("browser_download_url") ? asset["browser_download_url"] : "").ToString();
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                        name.IndexOf("Setup", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        info.InstallerName = name;
                        info.InstallerUrl = url;
                        break;
                    }
                }
            }
            return info;
        }

        // Tải bộ cài đặt mới nhất về %TEMP%\ICTCKey-Update\ và kiểm tra chữ ký đầu tệp PE ("MZ").
        public static Task<string> DownloadInstallerAsync(ReleaseInfo info)
        {
            return Task.Run(() =>
            {
                if (info == null || String.IsNullOrEmpty(info.InstallerUrl))
                    throw new InvalidOperationException("Bản phát hành này không có tệp bộ cài đặt (.exe).");

                string dir = Path.Combine(Path.GetTempPath(), "ICTCKey-Update");
                Directory.CreateDirectory(dir);
                string fileName = Path.GetFileName(String.IsNullOrEmpty(info.InstallerName) ? "ICTCKey-Setup.exe" : info.InstallerName);
                string target = Path.Combine(dir, fileName);
                string temp = target + ".part";

                var request = (HttpWebRequest)WebRequest.Create(info.InstallerUrl);
                request.UserAgent = "ICTCKey/" + CurrentVersion;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;

                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var output = File.Create(temp))
                {
                    var buffer = new byte[16384];
                    int read;
                    long total = 0;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > 50 * 1024 * 1024) throw new InvalidDataException("Tệp cài đặt vượt giới hạn 50 MB.");
                        output.Write(buffer, 0, read);
                    }
                }

                // Xác nhận tệp tải về là tệp thực thi Windows hợp lệ (header "MZ").
                var header = new byte[2];
                using (var fs = File.OpenRead(temp))
                {
                    if (fs.Read(header, 0, 2) != 2 || header[0] != 0x4D || header[1] != 0x5A)
                    {
                        File.Delete(temp);
                        throw new InvalidDataException("Tệp tải về không phải bộ cài Windows hợp lệ.");
                    }
                }

                if (File.Exists(target)) File.Delete(target);
                File.Move(temp, target);
                return target;
            });
        }

        public static void LaunchInstaller(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }

        private static Version ParseVersion(string tag)
        {
            string clean = (tag ?? "").Trim().TrimStart('v', 'V');
            int dash = clean.IndexOf('-');
            if (dash > 0) clean = clean.Substring(0, dash);
            Version v;
            if (!Version.TryParse(clean, out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }
}
