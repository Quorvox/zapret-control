using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Text;

namespace ZapretControl {
    internal static class Guide {
        internal static string Write(string dir) {
            var app = Assembly.GetExecutingAssembly();
            string html;
            using (var reader = new StreamReader(app.GetManifestResourceStream("Help.index.html"), Encoding.UTF8))
                html = reader.ReadToEnd();
            foreach (string name in new[] { "Logo.png", "Dark.png", "Servers.png", "Settings.png", "Tools.png", "Telegram.png" }) {
                using (var asset = app.GetManifestResourceStream("Help." + name))
                using (var buffer = new MemoryStream()) {
                    asset.CopyTo(buffer);
                    html = html.Replace("\"" + name + "\"", "\"data:image/png;base64," + Convert.ToBase64String(buffer.ToArray()) + "\"");
                }
            }
            string file = Path.Combine(dir, "Zapret-Control-Guide.html");
            File.WriteAllText(file, html, new UTF8Encoding(false));
            return file;
        }
        internal static void Open(string dir, bool first) {
            string marker = Path.Combine(dir, "guide.seen");
            if (first && File.Exists(marker))
                return;
            string file = Write(dir);
            Process.Start(new ProcessStartInfo(file) { UseShellExecute = true, Verb = "open" });
            File.WriteAllText(marker, "2.2");
        }
    }
}
