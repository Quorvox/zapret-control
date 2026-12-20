using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ZapretControl {
    public partial class MainForm : Window {
        readonly string dir, report;
        readonly Preferences prefs;
        readonly Engine engine;
        readonly Installer installer;
        readonly DispatcherTimer monitor = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        readonly DispatcherTimer toast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        CancellationTokenSource test, download;
        bool busy, ready, active;
        string server = "all";
        bool Dirty {
            get {
                return Options.Dirty || Lists.Dirty;
            }
        }
        bool Locked {
            get {
                return busy || engine.Running || download != null;
            }
        }
        internal MainForm(string path, Preferences preferences) {
            dir = path;
            prefs = preferences;
            report = Path.Combine(dir, "last-test.txt");
            installer = new Installer(dir);
            engine = new Engine(Path.Combine(dir, "zapret"));
            InitializeComponent();
            var area = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, area.Width);
            MinHeight = Math.Min(MinHeight, area.Height);
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
            Access.Text = Engine.IsAdmin() ? "Администратор" : "Обычный режим";
            InitTelegram();
            var nav = new[] { HomeNav, TelegramNav, OptionNav, ListNav, ToolNav };
            var pages = new UserControl[] { Home, Telegram, Options, Lists, Tools };
            foreach (var item in nav) {
                var current = item;
                current.Checked += delegate {
                    for (int i = 0; i < pages.Length; i++)
                        pages[i].Visibility = nav[i] == current ? Visibility.Visible : Visibility.Collapsed;
                    Heading.Text = current.Content.ToString();
                    Message.Visibility = Visibility.Collapsed;
                    SetReport();
                };
            }
            (prefs.Light ? Light : Dark).IsChecked = true;
            Dark.Checked += delegate {
                ChangeTheme(false);
            };
            Light.Checked += delegate {
                ChangeTheme(true);
            };
            Home.SavePrefs = SavePrefs;
            Options.Save.Click += delegate {
                TrySave(Options.Commit, "Настройки сохранены.");
            };
            Lists.Save.Click += delegate {
                TrySave(Lists.Commit, "Список сохранён.");
            };
            Home.Run.Click += async delegate { await Toggle(); };
            Home.Test.Click += delegate {
                if (test != null) {
                    CancelTest();
                    return;
                }
                if (Locked || !ready || !Saved())
                    return;
                try {
                    Picker.Init(engine, server);
                    Picker.Visibility = Visibility.Visible;
                    Picker.Servers.Focus();
                } catch (Exception ex) { Error(ex); }
            };
            Picker.Go.Click += async delegate {
                Picker.Visibility = Visibility.Collapsed;
                server = Picker.Key;
                await TestStrategies(Picker.One.IsChecked == true);
            };
            Tools.Service.Click += delegate {
                if (!Locked && ready && Saved())
                    Open(Path.Combine(engine.Root, "service.bat"), engine.Root);
            };
            Tools.Releases.Click += delegate {
                Open(Installer.Releases, dir);
            };
            Tools.Folder.Click += delegate {
                Open(dir, dir);
            };
            Tools.GuideButton.Click += delegate {
                ShowHelp(false);
            };
            QuickUpdate.Click += async delegate { ToolNav.IsChecked = true; await Install(null, false); };
            Tools.Update.Click += async delegate {
                if (download != null) {
                    download.Cancel();
                    return;
                }
                await Install(null, false);
            };
            Tools.Import.Click += async delegate {
                if (Locked || !Saved())
                    return;
                var picker = new OpenFileDialog { Title = "Выбери ZIP из релиза Flowseal", Filter = "ZIP-архив (*.zip)|*.zip", CheckFileExists = true };
                if (picker.ShowDialog(this) == true)
                    await Install(picker.FileName, false);
            };
            PreviewKeyDown += delegate (object sender, KeyEventArgs e) {
                if (e.Key == Key.F1) {
                    ShowHelp(false);
                    e.Handled = true;
                    return;
                }
                if (e.Key == Key.Escape) {
                    if (Picker.IsVisible)
                        Picker.Visibility = Visibility.Collapsed;
                    else if (Message.IsVisible)
                        Message.Visibility = Visibility.Collapsed;
                    else if (Home.IsVisible)
                        Home.ClearFilters();
                }
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && !Picker.IsVisible && Home.IsVisible) {
                    Home.Search.Focus();
                    Home.Search.SelectAll();
                    e.Handled = true;
                }
                if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control && !Picker.IsVisible) {
                    if (Options.IsVisible && Options.Save.IsEnabled)
                        TrySave(Options.Commit, "Настройки сохранены.");
                    if (Lists.IsVisible && Lists.Save.IsEnabled)
                        TrySave(Lists.Commit, "Список сохранён.");
                    e.Handled = true;
                }
            };
            StateChanged += delegate {
                bool max = WindowState == WindowState.Maximized;
                MaximizeButton.Content = max ? "\uE923" : "\uE922";
                Frame.Margin = new Thickness(max ? SystemParameters.WindowResizeBorderThickness.Left + 4 : 0);
            };
            Closing += OnClosing;
            Closed += delegate {
                monitor.Stop();
                toast.Stop();
            };
            ContentRendered += delegate {
                Home.Reveal();
            };
            monitor.Tick += delegate {
                if (proxyTask == null && wasRunning && !proxy.Running) {
                    linked = false;
                    ShowTelegram(null);
                    Tell("Процесс TgWsProxy завершился.", true);
                }
                if (!busy && active && !engine.Running) {
                    active = false;
                    engine.Stop();
                    EndLinkedProxy();
                    Refresh();
                    Tell("Процесс Zapret завершился.", true);
                }
            };
            toast.Tick += delegate {
                toast.Stop();
                Message.Visibility = Visibility.Collapsed;
            };
            HomeNav.IsChecked = true;
            Reload();
            monitor.Start();
            if (prefs.Warning != null)
                Tell(prefs.Warning, true);
        }
        void Reload() {
            ready = false;
            try {
                if (installer.Ready) {
                    Home.Init(prefs, engine.Strategies(), report);
                    Options.Init(engine.Root);
                    Lists.Init(engine.Root);
                    ready = Home.Items.Count > 0;
                    VersionLabel.Text = "Zapret " + installer.VersionText;
                } else {
                    VersionLabel.Text = "Нет Zapret";
                    ToolNav.IsChecked = true;
                }
                Tools.Build.Text = ready ? VersionLabel.Text : "Установка Zapret";
            } catch (Exception ex) { ToolNav.IsChecked = true; Error(ex); }
            Refresh();
        }
        void Refresh() {
            active = engine.Running;
            if (proxyTask == null)
                ShowTelegram(null);
            bool locked = Locked;
            Home.SetState(ready && download == null, busy, active, test != null);
            OptionNav.IsEnabled = ListNav.IsEnabled = ready && download == null;
            HomeNav.IsEnabled = ready;
            Options.Lock(locked);
            Lists.Lock(locked);
            Tools.Service.IsEnabled = !locked && ready;
            QuickUpdate.IsEnabled = !locked;
            Tools.Update.IsEnabled = !locked || download != null;
            Tools.Import.IsEnabled = !locked;
            Tools.Bar.Visibility = download != null ? Visibility.Visible : Visibility.Collapsed;
            Tools.UpdateLabel.Text = download != null ? "Отменить" : ready ? "Обновить" : "Скачать";
            SetReport();
        }
        void SetReport() {
            bool exists = File.Exists(report);
            Report.Visibility = exists && HomeNav.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (exists)
                ReportTitle.Text = "Отчёт от " + File.GetLastWriteTime(report).ToString("dd.MM.yyyy");
        }
        internal async Task HandleArgs(string[] args) {
            if (args.Length == 0) {
                Task install = !ready && !Directory.Exists(engine.Root) ? Install(null, true) : null;
                ShowHelp(true);
                if (install != null)
                    await install;
                return;
            }
            if (!ready || args.Length < 2 || !Engine.IsAdmin())
                return;
            int index;
            if (!Int32.TryParse(args[1], out index) || index < 0 || index >= Home.Items.Count)
                return;
            Home.SelectStrategy(Home.Items[index], false);
            Home.Reveal();
            if (args[0] == "--start")
                await Toggle();
            if (args[0] == "--test" || args[0] == "--one") {
                try {
                    server = args.Length == 3 ? args[2] : "all";
                    Picker.Init(engine, server);
                    if (server != Picker.Key)
                        throw new Exception("Сервер не найден.");
                    await TestStrategies(args[0] == "--one");
                } catch (Exception ex) { Error(ex); }
            }
        }
        void ShowHelp(bool first) {
            try {
                Guide.Open(dir, first);
            } catch (Exception ex) { Tell("Не удалось открыть инструкцию. " + ex.Message, true); }
        }
        async Task Install(string archive, bool first) {
            if (Locked || !Saved())
                return;
            try {
                download = new CancellationTokenSource();
                Refresh();
                if (Directory.Exists(engine.Root)) {
                    string conflict = await Task.Run(() => engine.Conflict());
                    if (conflict != null) {
                        Tell(conflict, true);
                        return;
                    }
                    if (download.IsCancellationRequested || Dirty)
                        return;
                }
                ToolNav.IsChecked = true;
                Message.Visibility = Visibility.Collapsed;
                var token = download.Token;
                Action<string> progress = s => Dispatcher.BeginInvoke(new Action(() => Tools.Status.Text = s));
                var message = await Task.Run(() => installer.Install(archive, first, progress, token));
                Tools.Status.Text = message;
                if (message.StartsWith("Zapret")) {
                    Reload();
                    HomeNav.IsChecked = ready;
                    Home.Reveal();
                }
                Tell(message, false);
            } catch (OperationCanceledException) { Tools.Status.Text = download != null && download.IsCancellationRequested ? "Установка отменена." : "Сеть не ответила вовремя. Повтори попытку или выбери ZIP."; } catch (Exception ex) { Tools.Status.Text = "Установка не удалась. " + ex.GetBaseException().Message + " Инструкция ниже."; ToolNav.IsChecked = true; } finally { if (download != null) download.Dispose(); download = null; Refresh(); }
        }
        bool Saved() {
            if (!Dirty)
                return true;
            if (Options.Dirty)
                OptionNav.IsChecked = true;
            else
                ListNav.IsChecked = true;
            Tell("Сначала сохрани изменения. При перезапуске они потеряются.", true);
            return false;
        }
        void TrySave(Action commit, string message) {
            try {
                if (!Locked && ready) {
                    commit();
                    Tell(message, false);
                }
            } catch (Exception ex) { Error(ex); }
        }
        void ChangeTheme(bool light) {
            prefs.Light = light;
            Theme.Apply(light);
            SavePrefs();
        }
        void SavePrefs() {
            try {
                prefs.Save();
            } catch (Exception ex) { Tell("Не удалось сохранить выбор. " + ex.Message, true); }
        }
        void OpenReport(object sender, RoutedEventArgs e) {
            Open(report, dir);
        }
        void Open(string item, string workingDir) {
            try {
                Process.Start(new ProcessStartInfo(item) { UseShellExecute = true, WorkingDirectory = workingDir });
            } catch (Exception ex) { Error(ex); }
        }
        void Error(Exception ex) {
            Tell(ex.GetBaseException().Message, true);
        }
        void Tell(string info, bool warning) {
            toast.Stop();
            Message.Visibility = Visibility.Visible;
            MessageText.Text = info;
            MessageText.ToolTip = info;
            MessageIcon.Text = warning ? "\uE7BA" : "\uE73E";
            MessageIcon.SetResourceReference(ForegroundProperty, warning ? "Amber" : "Success");
            if (!warning)
                toast.Start();
        }
        void OnClosing(object sender, CancelEventArgs e) {
            if (proxyTask != null) {
                e.Cancel = true;
                proxyTask.Cancel();
                Tell("Останавливаю операцию Telegram. Дождись завершения.", true);
                return;
            }
            if (busy || download != null) {
                e.Cancel = true;
                if (test != null)
                    CancelTest();
                if (download != null)
                    download.Cancel();
                Tell("Дождись завершения текущей операции перед закрытием.", true);
                return;
            }
            if (Dirty && MessageBox.Show(this, "Закрыть приложение и потерять несохранённые изменения?", "Zapret Control", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) {
                e.Cancel = true;
                return;
            }
            try {
                engine.Stop();
                proxy.Stop();
            } catch (Exception ex) { e.Cancel = true; Error(ex); }
        }
        void OnMinimize(object s, RoutedEventArgs e) {
            WindowState = WindowState.Minimized;
        }
        void OnMaximize(object s, RoutedEventArgs e) {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        void OnClose(object s, RoutedEventArgs e) {
            Close();
        }
        void Dismiss(object s, RoutedEventArgs e) {
            Message.Visibility = Visibility.Collapsed;
        }
    }
}
