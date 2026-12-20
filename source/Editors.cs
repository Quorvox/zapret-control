using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ZapretControl {
    public partial class ToolsView : UserControl {
        public ToolsView() {
            InitializeComponent();
        }
    }
    public partial class ProbeDialog : UserControl {
        public ProbeDialog() {
            InitializeComponent();
            Cancel.Click += delegate {
                Visibility = Visibility.Collapsed;
            };
        }
        internal string Key {
            get {
                return (string)((ListBoxItem)Servers.SelectedItem).Tag;
            }
        }
        internal string Title {
            get {
                return (string)((ListBoxItem)Servers.SelectedItem).Content;
            }
        }
        void Add(string key, string name) {
            Servers.Items.Add(new ListBoxItem { Tag = key, Content = name });
        }
        internal void Init(Engine engine, string key) {
            Servers.Items.Clear();
            var addresses = engine.Targets();
            Add("all", "Все серверы  ·  " + addresses.Count);
            foreach (string prefix in new[] { "Discord", "YouTube", "Google", "Cloudflare" })
                if (addresses.Any(x => x.Key.StartsWith(prefix)))
                    Add("group-" + prefix, prefix + "  ·  все адреса");
            foreach (var pair in addresses) {
                Uri uri;
                string endpoint = Uri.TryCreate(pair.Value, UriKind.Absolute, out uri) && uri.Host != "" ? uri.Host : pair.Value;
                Add(pair.Key, pair.Key + "  ·  " + endpoint);
            }
            Servers.SelectedItem = Servers.Items.Cast<ListBoxItem>().FirstOrDefault(i => (string)i.Tag == key) ?? Servers.Items[0];
            Servers.ScrollIntoView(Servers.SelectedItem);
        }
    }

    public partial class ListsView : UserControl {
        static readonly string[] Names = { "Домены", "Исключённые домены", "Исключённые IP" };
        static readonly string[] Files = { "list-general-user.txt", "list-exclude-user.txt", "ipset-exclude-user.txt" };
        static readonly string[] Hints ={"Добавь домены для обработки, по одному в строке. Например, example.org.",
            "Укажи домены, которые нужно пропускать без обработки. Один домен в строке.",
            "Укажи IP-адреса или подсети, которые нужно исключить. Один адрес в строке."};
        readonly TextBox[] boxes = new TextBox[3];
        readonly RadioButton[] tabs = new RadioButton[3];
        readonly string[] saved = new string[3];
        int index;
        string folder;
        bool locked;
        public ListsView() {
            InitializeComponent();
            for (int i = 0; i < 3; i++) {
                int n = i;
                tabs[i] = new RadioButton { Content = Names[i], Style = (Style)FindResource("Segment") };
                boxes[i] = new TextBox { FontFamily = new FontFamily("Consolas"), FontSize = 15, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(14) };
                System.Windows.Automation.AutomationProperties.SetName(boxes[i], Names[i]);
                Tabs.Children.Add(tabs[i]);
                Editors.Children.Add(boxes[i]);
                boxes[i].TextChanged += delegate {
                    Update();
                };
                tabs[i].Checked += delegate {
                    index = n;
                    Update();
                };
            }
            tabs[0].IsChecked = true;
        }
        internal void Init(string root) {
            folder = Path.Combine(root, "lists");
            for (int i = 0; i < 3; i++) {
                string file = Path.Combine(folder, Files[i]);
                boxes[i].Text = File.Exists(file) ? File.ReadAllText(file) : "";
                saved[i] = boxes[i].Text;
            }
            Update();
        }
        bool Changed(int n) {
            return saved[n] != null && boxes[n].Text != saved[n];
        }
        internal bool Dirty {
            get {
                return Enumerable.Range(0, 3).Any(Changed);
            }
        }
        internal void Lock(bool value) {
            locked = value;
            Update();
        }
        void Update() {
            for (int i = 0; i < 3; i++) {
                boxes[i].Visibility = index == i ? Visibility.Visible : Visibility.Collapsed;
                tabs[i].Content = Names[i] + (Changed(i) ? "  •" : "");
            }
            Info.Text = Hints[index];
            Stats.Text = locked ? "Для сохранения останови стратегию или проверку." : Files[index] + (Changed(index) ? "   ·   Есть изменения" : "");
            Save.IsEnabled = !locked && Changed(index);
        }
        internal void Commit() {
            if (locked || !Changed(index))
                return;
            File.WriteAllText(Path.Combine(folder, Files[index]), boxes[index].Text, new UTF8Encoding(false));
            saved[index] = boxes[index].Text;
            Update();
        }
    }
}
