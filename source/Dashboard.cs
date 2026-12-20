using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ZapretControl {
    internal sealed class Score {
        public string Value {
            get; private set;
        }
        public double Width {
            get; private set;
        }
        public string Level {
            get; private set;
        }
        public string Hint {
            get; private set;
        }
        public Score(string summary, string service) {
            var match = Regex.Match(summary, service + @":\s*(\d+)/(\d+)");
            int pass, total;
            if (match.Success && int.TryParse(match.Groups[1].Value, out pass) && int.TryParse(match.Groups[2].Value, out total) && total > 0 && pass <= total) {
                double ratio = (double)pass / total;
                Value = pass + "/" + total;
                Width = 54 * ratio;
                Level = ratio >= .85 ? "good" : ratio >= .5 ? "mid" : "low";
                Hint = String.Format("{0} из {1} запросов получили ответ. Видео и голос проверь отдельно.", pass, total);
            } else {
                Value = summary.StartsWith("Ошибка") ? "Ошибка" : summary == "Проверка" ? "…" : "-";
                if (service == "Сервер" && summary.Contains("Ping: "))
                    Value = summary.Split(new[] { "Ping: " }, StringSplitOptions.None)[1].Split('·')[0].Trim();
                Hint = String.IsNullOrEmpty(summary) ? "Нет данных о проверке" : summary;
            }
        }
    }

    internal sealed class Strategy : INotifyPropertyChanged {
        public string PathName {
            get; private set;
        }
        public string FileName {
            get {
                return Path.GetFileName(PathName);
            }
        }
        public string Id {
            get {
                return Path.GetFileNameWithoutExtension(PathName);
            }
        }
        public string Name {
            get; private set;
        }
        public bool Favorite {
            get; private set;
        }
        public string Star {
            get {
                return Favorite ? "\uE735" : "\uE734";
            }
        }
        public string FavoriteHint {
            get {
                return Favorite ? "Убрать из избранного" : "Добавить в избранное";
            }
        }
        public Score Discord {
            get; private set;
        }
        public Score Youtube {
            get; private set;
        }
        public Score Server {
            get; private set;
        }
        public bool Shown {
            get; private set;
        }
        public void Show(bool value) {
            if (Shown == value)
                return;
            Shown = value;
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs("Shown"));
        }
        public event PropertyChangedEventHandler PropertyChanged;
        void Publish() {
            if (PropertyChanged != null)
                PropertyChanged(this, new PropertyChangedEventArgs(""));
        }
        public Strategy(string file, bool favorite) {
            PathName = file;
            Favorite = favorite;
            Name = Regex.Replace(Id, @"^general(?: \((.*)\))?$", "General  ·  $1", RegexOptions.IgnoreCase).TrimEnd(' ', '·');
            SetResult("");
        }
        public void SetResult(string text) {
            Discord = new Score(text, "Discord");
            Youtube = new Score(text, "YouTube");
            Server = new Score(text, "Сервер");
            Publish();
        }
        public void FlipStar() {
            Favorite = !Favorite;
            Publish();
        }
        public override string ToString() {
            return Name;
        }
    }

    public partial class Dashboard : UserControl {
        Preferences prefs;
        internal Action SavePrefs;
        internal List<Strategy> Items = new List<Strategy>();
        internal Strategy ChosenStrategy;
        bool onlyFavorites;
        public Dashboard() {
            InitializeComponent();
            Rows.SelectionChanged += delegate {
                var choice = Rows.SelectedItem as Strategy;
                if (choice != null && choice != ChosenStrategy)
                    SelectStrategy(choice, true);
            };
            Search.TextChanged += delegate {
                Filter();
            };
            ClearSearch.Click += delegate {
                Search.Clear();
                Search.Focus();
            };
            Favorites.Click += delegate {
                onlyFavorites = !onlyFavorites;
                Filter();
            };
            Reset.Click += delegate {
                ClearFilters();
            };
        }
        internal void Init(Preferences preferences, string[] paths, string report) {
            prefs = preferences;
            Rows.ItemsSource = null;
            Items.Clear();
            ChosenStrategy = null;
            foreach (string path in paths.OrderBy(x => Regex.Replace(Path.GetFileNameWithoutExtension(x), @"\d+", m => m.Value.PadLeft(8, '0')), StringComparer.OrdinalIgnoreCase))
                Items.Add(new Strategy(path, prefs.Favorites.Contains(Path.GetFileName(path))));
            Rows.ItemsSource = Items;
            if (Items.Count > 0)
                SelectStrategy(Items.FirstOrDefault(x => x.FileName == prefs.Selected) ?? Items[0], false);
            Filter();
            SetScope(null);
            if (File.Exists(report))
            foreach (string line in File.ReadLines(report)) {
                if (line.StartsWith("Сервер: "))
                    SetScope(line.Substring(8));
                int pos = line.IndexOf("  |  ", StringComparison.Ordinal);
                if (pos < 0 || !line.StartsWith("general", StringComparison.OrdinalIgnoreCase))
                    continue;
                var item = Items.FirstOrDefault(x => x.Id == line.Substring(0, pos));
                if (item != null)
                    item.SetResult(line.Substring(pos + 5));
            }
        }
        internal void SetScope(string name) {
            bool custom = !String.IsNullOrWhiteSpace(name) && !name.StartsWith("Все серверы");
            ServerHeading.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            DiscordHeading.Visibility = YoutubeHeading.Visibility = custom ? Visibility.Collapsed : Visibility.Visible;
            ServerHeading.Text = name;
            ServerHeading.ToolTip = name;
            Rows.Tag = custom ? "custom" : "all";
        }
        internal void SelectStrategy(Strategy choice, bool save) {
            ChosenStrategy = choice;
            prefs.Selected = choice.FileName;
            Rows.SelectedItem = choice;
            Chosen.Text = choice.Name;
            Chosen.ToolTip = choice.FileName;
            if (save && SavePrefs != null)
                SavePrefs();
        }
        internal void Reveal() {
            if (ChosenStrategy != null && Rows.Items.Contains(ChosenStrategy))
                Rows.ScrollIntoView(ChosenStrategy);
        }
        internal void ClearFilters() {
            onlyFavorites = false;
            Search.Clear();
            Filter();
            Reveal();
        }
        void Filter() {
            string query = Search.Text.Trim();
            Placeholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ClearSearch.Visibility = Search.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Favorites.Content = onlyFavorites ? "\uE735" : "\uE734";
            Favorites.ToolTip = onlyFavorites ? "Все стратегии" : "Только избранные";
            Favorites.SetResourceReference(ForegroundProperty, onlyFavorites ? "AccentText" : "Muted");
            foreach (var x in Items)
                x.Show((!onlyFavorites || x.Favorite) && (x.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || x.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            int visible = Items.Count(x => x.Shown);
            Count.Text = visible.ToString();
            Empty.Visibility = visible == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (visible != 0)
                Rows.ScrollIntoView(Items.First(x => x.Shown));
            EmptyText.Text = Items.Count == 0 ? "Стратегии не найдены в папке zapret." : onlyFavorites && query == "" ? "Нажми на звезду рядом со стратегией, чтобы добавить её сюда." : "По этому запросу ничего не нашлось.";
            Reset.Visibility = Items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        void Star(object sender, RoutedEventArgs e) {
            var item = (Strategy)((Button)sender).DataContext;
            item.FlipStar();
            if (item.Favorite)
                prefs.Favorites.Add(item.FileName);
            else
                prefs.Favorites.Remove(item.FileName);
            if (SavePrefs != null)
                SavePrefs();
            if (onlyFavorites)
                Filter();
        }
        internal void SetState(bool ready, bool busy, bool running, bool testing) {
            bool locked = busy || running;
            Rows.IsEnabled = Search.IsEnabled = ClearSearch.IsEnabled = Favorites.IsEnabled = Reset.IsEnabled = !locked;
            Run.IsEnabled = ready && !busy;
            Test.IsEnabled = ready && (!locked || testing);
            RunTitle.Text = running && !testing ? "Остановить" : "Запустить";
            RunIcon.Data = Geometry.Parse(running && !testing ? "M0,0 L13,0 13,13 0,13 Z" : "M 0,1 Q 0,-1 2,0 L 12,6 Q 14,7 12,8 L 2,14 Q 0,15 0,13 Z");
            TestIcon.Text = testing ? "\uE711" : "\uE9D9";
            TestTitle.Text = testing ? "Отменить" : "Проверить";
            State.Text = !ready ? "Нет стратегий" : testing ? "Проверка" : busy ? "Запуск…" : running ? "Запущен" : "Остановлен";
            Signal.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, busy ? "Amber" : running ? "AccentText" : "Dim");
            ChosenLabel.Text = testing ? "Проверяется" : "Стратегия";
            Chosen.Text = ChosenStrategy == null ? "-" : ChosenStrategy.Name;
        }
        internal void SetProgress(int index) {
            var item = Items[index];
            State.Text = String.Format("Проверка   {0} / {1}", index + 1, Items.Count);
            Chosen.Text = item.Name;
            Rows.ScrollIntoView(item);
            item.SetResult("Проверка");
        }
    }
}
