using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace ZapretControl {
    internal sealed class TelegramProxy {
        internal const string Release = "https://github.com/Flowseal/tg-ws-proxy/releases/tag/v1.12.0";
        const string Download = "https://github.com/Flowseal/tg-ws-proxy/releases/download/v1.12.0/TgWsProxy_windows.exe";
        const string Sha256 = "859575ced24c65fadfa189bef8c75611f3f0a149633e553320434625fa84d67a";
        const string Host = "127.0.0.1";
        const int Port = 1443;
        readonly string folder, profile, file, config;
        Process process;
        IntPtr job;

        public TelegramProxy(string data) {
            folder = Path.Combine(data, "telegram", "1.12.0");
            profile = Path.Combine(folder, "TgWsProxy_data");
            file = Path.Combine(folder, "TgWsProxy_windows.exe");
            config = Path.Combine(profile, "config.json");
        }

        public bool Installed {
            get {
                return File.Exists(file);
            }
        }
        public bool Running {
            get {
                return process != null && !process.HasExited;
            }
        }

        public async Task Install(CancellationToken token) {
            Directory.CreateDirectory(folder);
            if (Installed) {
                CheckFile(File.ReadAllBytes(file));
                return;
            }
            using (var client = Installer.Client())
            using (var response = await client.GetAsync(Download, token).ConfigureAwait(false)) {
                response.EnsureSuccessStatusCode();
                if (response.RequestMessage.RequestUri.Scheme != "https")
                    throw new InvalidDataException("Для загрузки TgWsProxy нужен HTTPS.");
                byte[] bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                CheckFile(bytes);
                token.ThrowIfCancellationRequested();
                using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(bytes, 0, bytes.Length);
            }
        }

        internal static void CheckFile(byte[] bytes) {
            if (bytes.Length != 21843941 || Installer.Hash(bytes) != Sha256)
                throw new InvalidDataException("Проверка SHA-256 для TgWsProxy не пройдена. Запуск отменён.");
        }

        Dictionary<string, object> ReadConfig() {
            var json = new JavaScriptSerializer();
            var data = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(config));
            if (data == null || !data.ContainsKey("host") || !data.ContainsKey("port") ||
                !Object.Equals(data["host"], Host) || !Object.Equals(data["port"], Port))
                throw new InvalidDataException("Верни в TgWsProxy локальный адрес 127.0.0.1 и порт 1443.");
            return data;
        }

        void Prepare() {
            Directory.CreateDirectory(profile);
            if (!File.Exists(config)) {
                File.WriteAllText(config, "{\"host\":\"127.0.0.1\",\"port\":1443,\"check_updates\":false,\"autostart\":false}", new UTF8Encoding(false));
            }
            ReadConfig();
            // The connection instructions and button live in the Telegram tab.
            string marker = Path.Combine(profile, ".first_run_done_mtproto");
            if (!File.Exists(marker))
                File.WriteAllText(marker, "");
        }

        public async Task Start(CancellationToken token) {
            if (Running)
                return;
            if (Engine.IsAdmin())
                throw new InvalidOperationException("Для Telegram открой Zapret Control обычным двойным щелчком, без прав администратора.");
            Stop();
            if (!Installed)
                throw new FileNotFoundException("Сначала установи TgWsProxy в разделе Telegram.");
            if (PortInUse())
                throw new IOException("Порт 1443 занят. Если TgWsProxy уже запущен отдельно, закрой его через трей.");
            Prepare();
            using (var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var bytes = new MemoryStream()) {
                input.CopyTo(bytes);
                CheckFile(bytes.ToArray());
                token.ThrowIfCancellationRequested();
                job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero)
                    throw new IOException("Не удалось создать группу процессов TgWsProxy.");
                try {
                    process = Process.Start(new ProcessStartInfo(file, "--portable") {
                        WorkingDirectory = folder,
                        UseShellExecute = false
                    });
                    if (!AssignProcessToJobObject(job, process.Handle))
                        throw new IOException("Не удалось привязать TgWsProxy к окну приложения.");
                    for (int i = 0; i < 100 && Running; i++) {
                        await Task.Delay(200, token).ConfigureAwait(false);
                        if (OwnsListener())
                            return;
                    }
                    throw new IOException("TgWsProxy не открыл локальный порт. Проверь, не запущена ли другая копия.");
                } catch {
                    Stop();
                    throw;
                }
            }
        }

        public void Connect() {
            if (!Running || !OwnsListener())
                throw new InvalidOperationException("Сначала запусти локальный прокси.");
            object value;
            if (!ReadConfig().TryGetValue("secret", out value) ||
                !Regex.IsMatch(value as string ?? "", "^[a-fA-F0-9]{32}$"))
                throw new InvalidDataException("TgWsProxy ещё не подготовил подключение.");
            OpenClient("tg://proxy?server=127.0.0.1&port=1443&secret=dd" + value);
        }

        public static void OpenClient(string link) {
            try {
                Process.Start(new ProcessStartInfo(link) { UseShellExecute = true });
            } catch { throw new InvalidOperationException("Не удалось открыть Telegram. Установи клиент с поддержкой ссылок tg://."); }
        }

        static bool PortInUse() {
            foreach (var endpoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                if (endpoint.Port == Port && (endpoint.Address.Equals(IPAddress.Loopback) || endpoint.Address.Equals(IPAddress.Any)))
                    return true;
            return false;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll")]
        static extern bool AssignProcessToJobObject(IntPtr group, IntPtr process);
        [DllImport("kernel32.dll")]
        static extern bool IsProcessInJob(IntPtr process, IntPtr group, out bool belongs);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport("iphlpapi.dll")]
        static extern uint GetExtendedTcpTable(IntPtr table, ref int length, bool sort, int family, int type, uint reserved);

        bool Owned(Process candidate) {
            bool member;
            try {
                return job != IntPtr.Zero && IsProcessInJob(candidate.Handle, job, out member) && member &&
                    String.Equals(candidate.MainModule.FileName, file, StringComparison.OrdinalIgnoreCase);
            } catch { return false; }
        }

        bool OwnsListener() {
            int length = 0;
            const int ipv4 = 2, listenersWithPid = 3;
            GetExtendedTcpTable(IntPtr.Zero, ref length, false, ipv4, listenersWithPid, 0);
            if (length < 4)
                return false;
            IntPtr data = Marshal.AllocHGlobal(length);
            try {
                if (GetExtendedTcpTable(data, ref length, false, ipv4, listenersWithPid, 0) != 0)
                    return false;
                int count = Marshal.ReadInt32(data);
                for (int i = 0; i < count; i++) {
                    int row = 4 + 24 * i;
                    int port = Marshal.ReadByte(data, row + 8) * 256 + Marshal.ReadByte(data, row + 9);
                    if (port != Port || Marshal.ReadInt32(data, row + 4) != 0x0100007f)
                        continue;
                    using (var owner = Process.GetProcessById(Marshal.ReadInt32(data, row + 20)))
                        return Owned(owner);
                }
                return false;
            } catch (ArgumentException) { return false; } finally { Marshal.FreeHGlobal(data); }
        }

        public void Stop() {
            if (process != null) {
                // A portable build can have a launcher and a child of the same name.
                foreach (var child in Process.GetProcessesByName("TgWsProxy_windows")) {
                    using (child) {
                        if (child.Id == process.Id || !Owned(child))
                            continue;
                        try {
                            child.Kill();
                        } catch (InvalidOperationException) { }
                    }
                }
                try {
                    if (!process.WaitForExit(900))
                        process.Kill();
                } catch (InvalidOperationException) { }
                process.Dispose();
                process = null;
            }
            if (job != IntPtr.Zero) {
                CloseHandle(job);
                job = IntPtr.Zero;
            }
        }
    }
}
