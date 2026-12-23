using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ICTCKey
{
    internal sealed class Snippet
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Group { get; set; }
        public string Alias { get; set; }
        public string Body { get; set; }
    }

    internal sealed class Shortcut
    {
        public string Name { get; set; }
        public string Url { get; set; }
    }

    internal sealed class Catalog
    {
        public int Version { get; set; }
        public List<Snippet> Snippets { get; set; }
        public List<Shortcut> Links { get; set; }

        public static Catalog Empty()
        {
            return new Catalog { Version = 1, Snippets = new List<Snippet>(), Links = new List<Shortcut>() };
        }
    }

    internal sealed class Workspace
    {
        public int Version { get; set; }
        public Catalog Personal { get; set; }
        public Catalog Shared { get; set; }
        public string SharedSource { get; set; }

        public static Workspace New()
        {
            var personal = Catalog.Empty();
            personal.Snippets.Add(new Snippet
            {
                Id = Guid.NewGuid().ToString("N"), Title = "Mời họp", Group = "Văn phòng", Alias = "moi-hop",
                Body = "Kính mời {{người nhận}} tham dự cuộc họp về {{nội dung}} vào {{thời gian}}, tại {{địa điểm}}.\n\nTrân trọng."
            });
            personal.Snippets.Add(new Snippet
            {
                Id = Guid.NewGuid().ToString("N"), Title = "Xác nhận đã nhận hồ sơ", Group = "Văn phòng", Alias = "nhan-ho-so",
                Body = "Đã tiếp nhận hồ sơ {{tên hồ sơ}} của {{đơn vị}}. Chúng tôi sẽ phản hồi sau khi rà soát.\n\nTrân trọng."
            });
            return new Workspace { Version = 1, Personal = personal, Shared = Catalog.Empty(), SharedSource = "" };
        }
    }

    internal static class WorkspaceFiles
    {
        private const int MaxCatalogBytes = 1024 * 1024;
        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex Field = new Regex(@"\{\{([^{}\r\n]{1,72})\}\}");
        public static readonly string WorkspacePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ICTC", "ICTCKey", "workspace.json");

        public static Workspace Load()
        {
            if (!File.Exists(WorkspacePath)) return Workspace.New();
            var data = Serializer(MaxCatalogBytes * 2).Deserialize<Workspace>(ReadLocal(WorkspacePath, MaxCatalogBytes * 2));
            if (data == null || data.Version != 1) throw new InvalidDataException("Phiên bản workspace không được hỗ trợ.");
            Validate(data.Personal);
            Validate(data.Shared);
            return data;
        }

        public static void Save(Workspace data)
        {
            Validate(data.Personal);
            Validate(data.Shared);
            Directory.CreateDirectory(Path.GetDirectoryName(WorkspacePath));
            var json = Serializer(MaxCatalogBytes * 2).Serialize(data);
            WriteAtomic(WorkspacePath, json, MaxCatalogBytes * 2);
        }

        public static void Export(string path, Catalog catalog)
        {
            Validate(catalog);
            WriteAtomic(path, Serializer(MaxCatalogBytes).Serialize(catalog), MaxCatalogBytes);
        }

        public static Catalog Import(string path)
        {
            return ParseCatalog(ReadLocal(path, MaxCatalogBytes));
        }

        public static Task<Catalog> Fetch(string address)
        {
            var uri = HttpsUri(address);
            return Task.Run(() =>
            {
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.AllowAutoRedirect = false;
                request.Timeout = 10000;
                request.ReadWriteTimeout = 5000;
                request.Accept = "application/json";
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > MaxCatalogBytes)
                        throw new InvalidDataException("Danh mục tải về không hợp lệ hoặc vượt 1 MB.");
                    using (var stream = response.GetResponseStream())
                        return ParseCatalog(ReadLimited(stream, MaxCatalogBytes));
                }
            });
        }

        public static Uri HttpsUri(string address)
        {
            Uri uri;
            if (String.IsNullOrWhiteSpace(address) || address.Length > 2048 ||
                !Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
                String.IsNullOrEmpty(uri.Host) || !String.IsNullOrEmpty(uri.UserInfo))
                throw new InvalidDataException("Hãy nhập một địa chỉ HTTPS đầy đủ, không kèm thông tin đăng nhập.");
            return uri;
        }

        public static string SearchKey(string text)
        {
            var result = new StringBuilder();
            foreach (char value in (text ?? "").Normalize(NormalizationForm.FormD).ToLowerInvariant())
            {
                if (CharUnicodeInfo.GetUnicodeCategory(value) == UnicodeCategory.NonSpacingMark) continue;
                result.Append(value == 'đ' ? 'd' : value);
            }
            return result.ToString();
        }

        public static string[] Fields(string body)
        {
            return Field.Matches(body).Cast<Match>().Select(m => m.Groups[1].Value.Trim())
                .Where(name => name.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        }

        public static string Render(string body, IDictionary<string, string> values)
        {
            var rendered = Field.Replace(body, match =>
            {
                string value;
                return values.TryGetValue(match.Groups[1].Value.Trim(), out value) ? value : match.Value;
            });
            return rendered.Normalize(NormalizationForm.FormC);
        }

        private static Catalog ParseCatalog(string json)
        {
            var catalog = Serializer(MaxCatalogBytes).Deserialize<Catalog>(json);
            Validate(catalog);
            return catalog;
        }

        public static void Validate(Catalog catalog)
        {
            if (catalog == null || catalog.Version != 1 || catalog.Snippets == null || catalog.Links == null ||
                catalog.Snippets.Count > 500 || catalog.Links.Count > 100)
                throw new InvalidDataException("Danh mục cần Version 1, tối đa 500 mẫu và 100 liên kết.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in catalog.Snippets)
            {
                if (item == null || !Fits(item.Id, 80, true) || !ids.Add(item.Id) || !Fits(item.Title, 120, true) ||
                    !Fits(item.Group, 80, false) || !Fits(item.Alias, 40, false) || !Fits(item.Body, 12000, true) ||
                    Fields(item.Body).Length > 24)
                    throw new InvalidDataException("Mẫu có nội dung không hợp lệ, trùng mã hoặc vượt giới hạn 24 trường.");
            }
            foreach (var link in catalog.Links)
            {
                if (link == null || !Fits(link.Name, 100, true) || !Fits(link.Url, 2048, true))
                    throw new InvalidDataException("Liên kết thiếu tên hoặc địa chỉ.");
                HttpsUri(link.Url);
            }
            if (Utf8.GetByteCount(Serializer(MaxCatalogBytes).Serialize(catalog)) > MaxCatalogBytes)
                throw new InvalidDataException("Danh mục vượt 1 MB.");
        }

        private static bool Fits(string text, int limit, bool required)
        {
            if (text == null) return !required;
            if (text.Length > limit || (required && String.IsNullOrWhiteSpace(text))) return false;
            return Utf8.GetByteCount(text) <= limit * 4;
        }

        private static JavaScriptSerializer Serializer(int limit)
        {
            return new JavaScriptSerializer { MaxJsonLength = limit, RecursionLimit = 16 };
        }

        private static string ReadLocal(string path, int limit)
        {
            using (var stream = File.OpenRead(path)) return ReadLimited(stream, limit);
        }

        private static string ReadLimited(Stream stream, int limit)
        {
            using (var bytes = new MemoryStream())
            {
                var buffer = new byte[8192];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (bytes.Length + count > limit) throw new InvalidDataException("Tệp vượt giới hạn dung lượng.");
                    bytes.Write(buffer, 0, count);
                }
                return Utf8.GetString(bytes.ToArray()).TrimStart('\uFEFF');
            }
        }

        internal static void WriteAtomic(string path, string text, int limit)
        {
            if (Utf8.GetByteCount(text) > limit) throw new InvalidDataException("Dữ liệu vượt giới hạn dung lượng.");
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text, Utf8);
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
