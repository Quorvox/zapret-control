using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace ZapretControl {
    // Only the strategy launcher needs UAC. The UI, proxy and web checks stay with the user.
    internal sealed class StrategySession : IDisposable {
        readonly string name = "ZapretControl-" + Guid.NewGuid().ToString("N");
        static readonly string AppPath = Assembly.GetExecutingAssembly().Location;
        NamedPipeServerStream channel;
        StreamReader reader;
        StreamWriter writer;
        Process helper;
        bool started;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint id);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint id);

        public bool Running {
            get {
                return started && helper != null && !helper.HasExited;
            }
        }

        public async Task Connect() {
            var owner = WindowsIdentity.GetCurrent().User;
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(owner, PipeAccessRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null),
                PipeAccessRights.FullControl, AccessControlType.Deny));
            channel = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous, 4096, 4096, security);
            var connection = channel.WaitForConnectionAsync();
            try {
                helper = Process.Start(new ProcessStartInfo(AppPath, "--strategy-host " + name) {
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                });
            } catch (Win32Exception ex) {
                if (ex.NativeErrorCode == 1223)
                    throw new InvalidOperationException("Запрос прав отменён. Ничего не запущено.");
                throw;
            }
            if (await Task.WhenAny(connection, Task.Delay(12000)) != connection)
                throw new TimeoutException("Запуск от администратора не подтверждён. Используй ту же учётную запись Windows.");
            await connection;
            uint id;
            if (!GetNamedPipeClientProcessId(channel.SafePipeHandle, out id) || helper.Id != id)
                throw new IOException("Не удалось подтвердить процесс запуска.");
            reader = new StreamReader(channel, Encoding.UTF8);
            writer = new StreamWriter(channel, new UTF8Encoding(false)) { AutoFlush = true };
            await Reply();
        }

        async Task Reply() {
            var response = reader.ReadLineAsync();
            if (await Task.WhenAny(response, Task.Delay(16000)) != response) {
                Dispose();
                throw new TimeoutException("Zapret не ответил вовремя.");
            }
            string text = await response;
            if (text != "OK")
                throw new IOException(text ?? "Процесс запуска завершился.");
        }

        public async Task Start(string path) {
            await writer.WriteLineAsync(Path.GetFileName(path));
            await Reply();
            started = true;
        }

        public async Task Stop() {
            if (!Running)
                return;
            await writer.WriteLineAsync("stop");
            await Reply();
            started = false;
        }

        public void Dispose() {
            started = false;
            if (channel != null)
                channel.Dispose();
            if (helper != null)
                helper.Dispose();
            channel = null;
            helper = null;
        }

        public static async Task Host(string name) {
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^ZapretControl-[0-9a-f]{32}$"))
                return;
            using (var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut,
                PipeOptions.Asynchronous, TokenImpersonationLevel.Identification)) {
                await pipe.ConnectAsync(8000);
                uint peer;
                if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out peer))
                    return;
                using (var parent = Process.GetProcessById((int)peer)) {
                    if (!String.Equals(parent.MainModule.FileName, AppPath, StringComparison.OrdinalIgnoreCase))
                        return;
                }
                var engine = new Engine(Path.Combine(Installer.DataDir(), "zapret"));
                var input = new StreamReader(pipe, Encoding.UTF8);
                var output = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                await output.WriteLineAsync("OK");
                try {
                    while (true) {
                        var read = input.ReadLineAsync();
                        while (engine.Running && !read.IsCompleted) {
                            if (await Task.WhenAny(read, Task.Delay(500)) == read)
                                break;
                            if (!engine.Running)
                                return;
                        }
                        string request = await read;
                        if (request == null)
                            return;
                        string result = "OK";
                        try {
                            if (request == "stop")
                                engine.Stop();
                            else {
                                if (engine.Running)
                                    throw new InvalidOperationException("Стратегия уже запущена.");
                                string file = engine.Strategies().FirstOrDefault(s => Path.GetFileName(s) == request);
                                if (file == null)
                                    throw new InvalidOperationException("Стратегия не найдена.");
                                await engine.Start(file);
                            }
                        } catch (Exception ex) {
                            result = ex.Message.Replace('\r', ' ').Replace('\n', ' ');
                        }
                        await output.WriteLineAsync(result);
                    }
                } finally { engine.Stop(); }
            }
        }
    }
}
