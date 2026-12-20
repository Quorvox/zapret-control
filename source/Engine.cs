using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Principal;
using System.ServiceProcess;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace ZapretControl {
    sealed class Engine {
        public readonly string Root;
        Process owned;
        StrategySession session;
        public string ProbeDetails {
            get; private set;
        }
        public Engine(string root) {
            Root = root;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetShortPathName(string path, StringBuilder output, uint capacity);
        static string ShortPath(string path) {
            var value = new StringBuilder(1024);
            uint size = GetShortPathName(path, value, (uint)value.Capacity);
            return size > 0 && size < value.Capacity ? value.ToString() : path;
        }
        public bool Running {
            get {
                try {
                    return session != null ? session.Running : owned != null && !owned.HasExited;
                } catch { return false; }
            }
        }
        public async Task Authorize() {
            if (IsAdmin())
                return;
            Stop();
            session = new StrategySession();
            try {
                await session.Connect();
            } catch { Stop(); throw; }
        }
        public Task StopCurrent() {
            return session != null ? session.Stop() : Task.Run(() => Stop());
        }
        public static bool IsAdmin() {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        }
        public string[] Strategies() {
            return Directory.GetFiles(Root, "general*.bat").OrderBy(x => String.Equals(Path.GetFileName(x), "general.bat", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public void Stop() {
            if (session != null) {
                session.Dispose();
                session = null;
                return;
            }
            if (Running) {
                owned.Kill();
                owned.WaitForExit(5000);
            }
            if (owned != null) {
                owned.Dispose();
                owned = null;
            }
        }
        public string Conflict() {
            foreach (string n in new[] { "winws", "winws2" })
                foreach (Process p in Process.GetProcessesByName(n)) {
                    try {
                        if (owned == null || p.Id != owned.Id)
                            return "Уже запущен " + n + ". Останови его перед запуском или проверкой.";
                    } finally { p.Dispose(); }
                }
            try {
                using (var service = new ServiceController("zapret")) {
                    if (service.Status != ServiceControllerStatus.Stopped)
                        return "Служба zapret запущена. Останови её через service.bat перед запуском или проверкой.";
                }
            } catch (InvalidOperationException ex) {
                var win32 = ex.InnerException as System.ComponentModel.Win32Exception;
                if (win32 == null || win32.NativeErrorCode != 1060)
                    return "Не удалось проверить службу zapret: " + ex.Message;
            }
            return null;
        }
        public async Task Start(string path) {
            if (session != null) {
                await session.Start(path);
                return;
            }
            if (!IsAdmin())
                throw new InvalidOperationException("Для запуска необходимы права администратора.");
            if (!File.Exists(path) || !Strategies().Contains(path, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("Стратегия не найдена.");
            string conflict = Conflict();
            if (conflict != null)
                throw new InvalidOperationException(conflict);
            string launchPath = Path.Combine(ShortPath(Root), Path.GetFileName(path));
            if (launchPath.IndexOfAny(new[] { '%', '&', '^', '!', '|', '<', '>' }) >= 0)
                throw new IOException("Перенеси программу в папку без специальных символов.");
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c \"\"" + launchPath + "\"\"") { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
            psi.EnvironmentVariables["NO_UPDATE_CHECK"] = "1";
            using (var launcher = Process.Start(psi)) {
                for (int i = 0; i < 80; i++) {
                    await Task.Delay(100);
                    Process[] found = Process.GetProcessesByName("winws2");
                    foreach (var p in found) {
                        try {
                            string exe = p.MainModule.FileName;
                            if (String.Equals(ShortPath(exe), ShortPath(Path.Combine(Root, "bin", "winws2.exe")), StringComparison.OrdinalIgnoreCase)) {
                                owned = p;
                                break;
                            }
                        } catch { p.Dispose(); }
                        if (owned != p)
                            p.Dispose();
                    }
                    if (owned != null) {
                        await Task.Delay(600);
                        if (Running)
                            return;
                        break;
                    }
                }
            }
            Stop();
            throw new InvalidOperationException("Стратегия не запустилась. Проверь права администратора и наличие других фильтров.");
        }
        public List<KeyValuePair<string, string>> Targets() {
            var targets = new List<KeyValuePair<string, string>>();
            foreach (string line in File.ReadAllLines(Path.Combine(Root, "utils", "targets.txt"))) {
                var match = Regex.Match(line, "^\\s*(\\w+)\\s*=\\s*\"([^\"]+)\"\\s*$");
                if (match.Success)
                    targets.Add(new KeyValuePair<string, string>(match.Groups[1].Value, match.Groups[2].Value));
            }
            if (targets.Count == 0)
                throw new InvalidOperationException("В utils\\targets.txt нет адресов для проверки.");
            return targets;
        }
        public async Task<string> Probe(string key, CancellationToken token) {
            var targets = Targets().Where(t => key == "all" || key == t.Key || (key.StartsWith("group-") && t.Key.StartsWith(key.Substring(6), StringComparison.OrdinalIgnoreCase))).ToArray();
            if (targets.Length == 0)
                throw new InvalidOperationException("Сервер отсутствует в targets.txt.");
            TargetResult[] results;
            using (var limit = new SemaphoreSlim(4)) {
                var jobs = targets.Select(async target => {
                    await limit.WaitAsync(token).ConfigureAwait(false);
                    try {
                        return await Task.Run(() => CheckTarget(target.Key, target.Value, token), token).ConfigureAwait(false);
                    } finally { limit.Release(); }
                }).ToArray();
                results = await Task.WhenAll(jobs).ConfigureAwait(false);
            }
            ProbeDetails = String.Join(Environment.NewLine, results.Select(r => r.Detail));
            Func<string, string> group = prefix => {
                var selected = results.Where(r => r.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
                return selected.Length == 0 ? "нет адресов" : selected.Sum(x => x.Success) + "/" + selected.Sum(x => x.Total);
            };
            string extra = "";
            if (key != "all") {
                int total = results.Sum(x => x.Total);
                extra = total > 0 ? "Сервер: " + results.Sum(x => x.Success) + "/" + total + "  ·  " : results[0].Detail + "  ·  ";
            }
            return extra + "Discord: " + group("Discord") + "  ·  YouTube: " + group("YouTube") + "  ·  подробнее в last-test.txt";
        }
        sealed class TargetResult {
            public string Name, Detail; public int Success, Total;
        }
        static TargetResult CheckTarget(string name, string target, CancellationToken token) {
            token.ThrowIfCancellationRequested();
            var result = new TargetResult { Name = name };
            string host;
            if (target.StartsWith("PING:", StringComparison.OrdinalIgnoreCase))
                host = target.Substring(5);
            else {
                Uri url;
                if (!Uri.TryCreate(target, UriKind.Absolute, out url) || (url.Scheme != "https" && url.Scheme != "http")) {
                    result.Detail = name + ": неверный адрес";
                    return result;
                }
                host = url.Host;
                var parts = new List<string>();
                string[] labels = { "HTTP", "TLS1.2", "TLS1.3" };
                string[] flags = { "--http1.1", "--tlsv1.2 --tls-max 1.2", "--tlsv1.3 --tls-max 1.3" };
                for (int i = 0; i < flags.Length; i++) {
                    token.ThrowIfCancellationRequested();
                    var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "curl.exe"), "-q --noproxy * -I -s -m 4 --connect-timeout 2 -o NUL -w \"%{http_code}\" --show-error " + flags[i] + " -- \"" + url.AbsoluteUri + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                    using (var process = Process.Start(psi)) {
                        while (!process.WaitForExit(100))
                        if (token.IsCancellationRequested) {
                            try {
                                process.Kill();
                            } catch { }
                            token.ThrowIfCancellationRequested();
                        }
                        string code = process.StandardOutput.ReadToEnd().Trim(), error = process.StandardError.ReadToEnd();
                        bool ok = process.ExitCode == 0;
                        result.Total++;
                        if (ok)
                            result.Success++;
                        string state = ok ? "OK (HTTP " + code + ")" : (process.ExitCode == 35 ? "UNSUP" : "ERROR");
                        if (!ok && Regex.IsMatch(error, "Could not resolve host|certificate|self[- ]?signed", RegexOptions.IgnoreCase))
                            state = "SSL/DNS";
                        parts.Add(labels[i] + ":" + state);
                    }
                }
                result.Detail = name + "  " + String.Join("  ", parts);
            }
            try {
                using (var ping = new Ping()) {
                    var response = ping.Send(host, 1000);
                    result.Detail = (result.Detail ?? name) + "  |  Ping: " + (response.Status == IPStatus.Success ? response.RoundtripTime + " мс" : "тайм-аут");
                }
            } catch { result.Detail = (result.Detail ?? name) + "  |  Ping: тайм-аут"; }
            return result;
        }
    }
}
