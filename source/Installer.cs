using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ZapretControl {
    internal sealed class Installer {
        public const string Releases = "https://github.com/Flowseal/zapret-discord-youtube/releases";
        const string Api = "https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest";
        const string Pin = "d684dd566ff286a4c4fc5615e06455058859f01e98142e2853468a9509ac3d70";
        const int Limit = 32 * 1024 * 1024;
        readonly string dir, root;
        public Installer(string path) {
            dir = path;
            root = Path.Combine(dir, "zapret");
        }
        public static string DataDir() {
            string app = AppDomain.CurrentDomain.BaseDirectory;
            // A standalone download must not pick up a neighbouring folder in Downloads.
            if (File.Exists(Path.Combine(app, "source", "ZapretControl.csproj")) && File.Exists(Path.Combine(app, "zapret", "bin", "winws2.exe")))
                return app;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretControl");
        }
        public string VersionText {
            get {
                return ReadVersion(root);
            }
        }
        public bool Ready {
            get {
                return Complete(root);
            }
        }
        static string ReadVersion(string path) {
            string service = Path.Combine(path, "service.bat");
            if (!File.Exists(service))
                return "";
            var m = Regex.Match(File.ReadAllText(service), @"LOCAL_VERSION=(\d+\.\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
            return m.Groups[1].Value;
        }
        static bool Complete(string folder) {
            return new[] { @"bin\winws2.exe", @"bin\WinDivert.dll", @"bin\WinDivert64.sys", @"bin\cygwin1.dll", "service.bat", "general.bat", @"lists\ipset-all.txt", @"utils\targets.txt", @"lua\zapret-lib.lua" }.All(x => File.Exists(Path.Combine(folder, x)));
        }
        public sealed class Release {
            public string tag_name {
                get; set;
            }
            public bool prerelease {
                get; set;
            }
            public bool draft {
                get; set;
            }
            public Asset[] assets {
                get; set;
            }
        }
        public sealed class Asset {
            public string name {
                get; set;
            }
            public string digest {
                get; set;
            }
            public string browser_download_url {
                get; set;
            }
        }
        static string FileName(string v) {
            return "zapret-discord-youtube-" + v + ".zip";
        }
        static string Url(string v) {
            return Releases + "/download/" + v + "/" + FileName(v);
        }
        internal static HttpClient Client() {
            System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.SystemDefault;
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(35), MaxResponseContentBufferSize = Limit };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ZapretControl/2.2");
            return client;
        }
        internal static async Task<Release> Latest(HttpClient client, CancellationToken cancel) {
            using (var response = await client.GetAsync(Api, cancel).ConfigureAwait(false)) {
                response.EnsureSuccessStatusCode();
                var result = new JavaScriptSerializer().Deserialize<Release>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (result == null || result.assets == null || result.prerelease || result.draft || !Regex.IsMatch(result.tag_name ?? "", @"^2\.\d+\.\d+(\.\d+)?$"))
                    throw new InvalidDataException("Нет совместимого стабильного выпуска Zapret 2.x.");
                return result;
            }
        }
        internal static string Digest(Release info) {
            var asset = info.assets.SingleOrDefault(x => x.name == FileName(info.tag_name) && x.browser_download_url == Url(info.tag_name));
            if (asset == null || !Regex.IsMatch(asset.digest ?? "", "^sha256:[0-9a-f]{64}$"))
                throw new InvalidDataException("У выпуска нет ZIP с контрольной суммой SHA-256.");
            string hash = asset.digest.Substring(7);
            if (info.tag_name == "2.0.0" && hash != Pin)
                throw new InvalidDataException("Контрольная сумма выпуска изменилась.");
            return hash;
        }
        internal static string Hash(byte[] bytes) {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        public async Task<string> Install(string archive, bool first, Action<string> progress, CancellationToken cancel) {
            using (var client = Client()) {
                string version = "2.0.0", digest = Pin;
                byte[] data = null;
                if (archive != null) {
                    if (new FileInfo(archive).Length > Limit)
                        throw new InvalidDataException("Слишком большой ZIP.");
                    data = File.ReadAllBytes(archive);
                }
                if (!first && (data == null || Hash(data) != Pin)) {
                    progress("Получаю список выпусков с GitHub…");
                    var release = await Latest(client, cancel).ConfigureAwait(false);
                    version = release.tag_name;
                    digest = Digest(release);
                }
                Version local;
                if (Version.TryParse(VersionText, out local) && Ready) {
                    if (local > Version.Parse(version))
                        throw new InvalidDataException("Уже установлена более новая версия Zapret.");
                    if (archive == null && local == Version.Parse(version))
                        return "Установлена актуальная версия Zapret " + version + ".";
                }
                if (data == null) {
                    progress("Скачиваю Zapret " + version + " с GitHub…");
                    using (var response = await client.GetAsync(Url(version), cancel).ConfigureAwait(false)) {
                        response.EnsureSuccessStatusCode();
                        if (response.RequestMessage.RequestUri.Scheme != "https")
                            throw new InvalidDataException("Требуется HTTPS.");
                        data = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    }
                }
                if (Hash(data) != digest)
                    throw new InvalidDataException("ZIP не совпадает с проверенным выпуском Flowseal. Установка отменена.");
                progress("Проверяю состав архива и переношу настройки…");
                cancel.ThrowIfCancellationRequested();
                Unpack(data, version, cancel);
                return "Zapret " + version + " готов. Выбери стратегию и нажми «Запустить».";
            }
        }
        internal void Unpack(byte[] data, string version, CancellationToken cancel) {
            string id = Guid.NewGuid().ToString("N");
            string stage = Path.Combine(dir, "install-" + id);
            string prefix = "zapret-discord-youtube-" + version + "/";
            using (var zip = new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read)) {
                if (zip.Entries.Count > 2000 || zip.Entries.Sum(e => e.Length) > 128L * 1024 * 1024)
                    throw new InvalidDataException("Архив превышает лимит распаковки.");
                Directory.CreateDirectory(stage);
                foreach (var e in zip.Entries) {
                    cancel.ThrowIfCancellationRequested();
                    string entry = e.FullName.Replace('\\', '/');
                    if (entry.StartsWith(prefix, StringComparison.Ordinal))
                        entry = entry.Substring(prefix.Length);
                    if (entry == "" || entry.EndsWith("/"))
                        continue;
                    if (entry.Contains(":") || Path.IsPathRooted(entry) || entry.Split('/').Any(s => s == "." || s == ".." || s.TrimEnd(' ', '.') != s || s.Length == 0))
                        throw new InvalidDataException("Недопустимый путь в архиве.");
                    string path = Path.GetFullPath(Path.Combine(stage, entry));
                    if (!path.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Недопустимый путь.");
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (var from = e.Open())
                    using (var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                        from.CopyTo(to);
                }
            }
            if (!Complete(stage) || ReadVersion(stage) != version)
                throw new InvalidDataException("Состав архива не соответствует версии. Проверь журнал защиты Windows.");
            string backup = Path.Combine(dir, "backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + id.Substring(0, 6));
            bool existing = Directory.Exists(root);
            if (existing) {
                foreach (string file in new[] { @"lists\list-general-user.txt", @"lists\list-exclude-user.txt", @"lists\ipset-exclude-user.txt", @"utils\game_filter.enabled", @"utils\youtube_ws.enabled", @"lists\ipset-all.txt" }) {
                    string source = Path.Combine(root, file);
                    if (File.Exists(source))
                        File.Copy(source, Path.Combine(stage, file), true);
                }
                string previous = Path.Combine(root, @"lists\ipset-all.txt.backup");
                // Keep a locally modified IPSet, but allow a new stock backup on update.
                if (File.Exists(previous) && !File.Exists(Path.Combine(stage, @"lists\ipset-all.txt.backup")))
                    File.Copy(previous, Path.Combine(stage, @"lists\ipset-all.txt.backup"));
            }
            cancel.ThrowIfCancellationRequested();
            if (existing)
                Directory.Move(root, backup);
            try {
                Directory.Move(stage, root);
            } catch { if (existing && !Directory.Exists(root)) Directory.Move(backup, root); throw; }
        }
    }
}
