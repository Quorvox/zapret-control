using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

namespace ZapretControl {
    public partial class SettingsView : UserControl {
        string root;
        string original;
        bool locked;
        public SettingsView() {
            InitializeComponent();
            AddModes(Game, new[] { "disabled", "all", "tcp", "udp" }, new[] { "Выкл.", "TCP и UDP", "Только TCP", "Только UDP" });
            AddModes(YouTube, new[] { "disabled", "ws-fake", "ws-disorder", "ws-disorder2" }, new[] { "Выкл.", "WS Fake", "WS Disorder", "WS Disorder 2" });
            AddModes(IpSet, new[] { "none", "any", "loaded" }, new[] { "Выкл.", "Все адреса", "Из списка" });
            Tcp.TextChanged += delegate {
                Update();
            };
            Udp.TextChanged += delegate {
                Update();
            };
        }
        void AddModes(Panel panel, string[] keys, string[] names) {
            for (int i = 0; i < keys.Length; i++) {
                var button = new RadioButton { Content = names[i], Tag = keys[i], Style = (Style)FindResource("Segment") };
                panel.Children.Add(button);
                button.Checked += delegate {
                    Update();
                };
            }
        }
        static void Set(Panel panel, string value) {
            var buttons = panel.Children.Cast<RadioButton>();
            (buttons.FirstOrDefault(b => (string)b.Tag == value) ?? buttons.First()).IsChecked = true;
        }
        static string Read(Panel panel) {
            return panel.Children.Cast<RadioButton>().Where(b => b.IsChecked == true).Select(b => (string)b.Tag).FirstOrDefault();
        }
        static string Value(string[] lines, string key, string def) {
            foreach (string line in lines)
            if (line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))
                return line.Substring(key.Length + 1).Trim();
            return def;
        }
        static string[] LoadFile(string file) {
            return File.Exists(file) ? File.ReadAllLines(file) : new string[0];
        }
        static string IpMode(string contents) {
            return String.IsNullOrWhiteSpace(contents) ? "any" : contents.Contains("203.0.113.113/32") ? "none" : "loaded";
        }
        string IpPath {
            get {
                return Path.Combine(root, "lists", "ipset-all.txt");
            }
        }
        string GamePath {
            get {
                return Path.Combine(root, "utils", "game_filter.enabled");
            }
        }
        string YoutubePath {
            get {
                return Path.Combine(root, "utils", "youtube_ws.enabled");
            }
        }
        string Snapshot {
            get {
                return String.Join("|", Read(Game), Tcp.Text.Trim(), Udp.Text.Trim(), Read(YouTube), Read(IpSet));
            }
        }
        internal bool Dirty {
            get {
                return original != null && original != Snapshot;
            }
        }
        internal void Init(string dir) {
            root = dir;
            var game = LoadFile(GamePath);
            Set(Game, Value(game, "mode", "disabled"));
            Tcp.Text = Value(game, "tcp", "1024-65535");
            Udp.Text = Value(game, "udp", "1024-65535");
            Set(YouTube, Value(LoadFile(YoutubePath), "mode", "ws-disorder"));
            Set(IpSet, IpMode(File.ReadAllText(IpPath)));
            original = Snapshot;
            Update();
        }
        internal void Lock(bool value) {
            locked = value;
            Update();
        }
        void Update() {
            bool enabled = Read(Game) != "disabled";
            // Keep fields visible when disabled to make saved ranges discoverable.
            Tcp.IsEnabled = enabled && Read(Game) != "udp";
            Udp.IsEnabled = enabled && Read(Game) != "tcp";
            PortHelp.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
            IpHelp.Text = Read(IpSet) == "none" ? "Фильтр по IP-адресам выключен. Сохранённый список можно включить позже." : Read(IpSet) == "any" ? "Фильтр будет применяться ко всем IP-адресам." : "Фильтр будет использовать адреса из ipset-all.txt.";
            Caption.Text = locked ? "Для сохранения останови стратегию или проверку." : Dirty ? "Есть изменения. Они вступят в силу при следующем запуске стратегии." : "Настройки применяются при запуске стратегии.";
            Save.IsEnabled = !locked && Dirty;
        }
        internal static bool ValidPorts(string text) {
            foreach (string part in text.Split(',')) {
                if (!Regex.IsMatch(part, @"^[0-9]{1,5}(-[0-9]{1,5})?$"))
                    return false;
                var n = part.Split('-').Select(Int32.Parse).ToArray();
                if (n[0] < 1 || n[0] > 65535 || n.Length == 2 && (n[1] < n[0] || n[1] > 65535))
                    return false;
            }
            return true;
        }
        internal void Commit() {
            if (locked || !Dirty)
                return;
            string[] old = original.Split('|');
            string tcp = Tcp.IsEnabled ? Tcp.Text.Trim() : old[1], udp = Udp.IsEnabled ? Udp.Text.Trim() : old[2];
            if (!ValidPorts(tcp) || !ValidPorts(udp)) {
                var field = !ValidPorts(tcp) ? Tcp : Udp;
                field.Focus();
                field.SelectAll();
                throw new Exception((field == Tcp ? "TCP" : "UDP") + " - укажи порты от 1 до 65535 и диапазоны по возрастанию, например 443,1024-65535.");
            }
            string list = IpPath, backup = list + ".backup", mode = Read(IpSet);
            if (mode != old[4]) {
                string current = IpMode(File.ReadAllText(list));
                if (mode == "loaded" && current != "loaded" && (!File.Exists(backup) || IpMode(File.ReadAllText(backup)) != "loaded"))
                    throw new Exception("Список IPSet не найден. Обнови его через service.bat в разделе «Инструменты».");
                if (current == "loaded" && mode != "loaded")
                    File.Copy(list, backup, true);
                if (mode == "loaded" && current != "loaded")
                    File.Copy(backup, list, true);
                else if (mode == "none")
                    File.WriteAllText(list, "203.0.113.113/32\r\n", Encoding.ASCII);
                else if (mode == "any")
                    File.WriteAllText(list, "", Encoding.ASCII);
            }
            if (Read(Game) != old[0] || tcp != old[1] || udp != old[2])
                File.WriteAllText(GamePath, "mode=" + Read(Game) + "\r\ntcp=" + tcp + "\r\nudp=" + udp + "\r\n", Encoding.ASCII);
            if (Read(YouTube) != old[3])
                File.WriteAllText(YoutubePath, "mode=" + Read(YouTube) + "\r\n", Encoding.ASCII);
            Tcp.Text = tcp;
            Udp.Text = udp;
            original = Snapshot;
            Update();
        }
    }
}
