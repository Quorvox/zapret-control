using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ZapretControl {
    internal sealed class Preferences {
        private string file;
        public bool Light;
        public bool Telegram;
        public bool OpenTelegram;
        public string Selected;
        public readonly HashSet<string> Favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string Warning;
        public static Preferences Load(string dir) {
            var prefs = new Preferences { file = Path.Combine(dir, "control.ini") };
            try {
                if (File.Exists(prefs.file))
                foreach (string line in File.ReadAllLines(prefs.file)) {
                    if (line == "theme=light")
                        prefs.Light = true;
                    if (line == "telegram=on")
                        prefs.Telegram = true;
                    if (line == "open-telegram=on")
                        prefs.OpenTelegram = true;
                    if (line.StartsWith("selected="))
                        prefs.Selected = line.Substring(9);
                    if (line.StartsWith("favorite="))
                        prefs.Favorites.Add(line.Substring(9));
                }
            } catch (Exception ex) { prefs.Warning = "Не удалось прочитать control.ini. " + ex.Message; }
            return prefs;
        }
        public void Save() {
            var lines = new List<string> { "theme=" + (Light ? "light" : "dark"), "selected=" + Selected };
            lines.Add(Telegram ? "telegram=on" : "telegram=off");
            lines.Add(OpenTelegram ? "open-telegram=on" : "open-telegram=off");
            lines.AddRange(Favorites.OrderBy(s => s).Select(s => "favorite=" + s));
            File.WriteAllLines(file, lines, new UTF8Encoding(false));
        }
    }
    public partial class Splash : System.Windows.Window {
        public Splash() {
            InitializeComponent();
        }
    }
}
