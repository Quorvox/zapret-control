using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace ZapretControl {
    public partial class TelegramView : UserControl {
        public TelegramView() {
            InitializeComponent();
        }
    }

    public partial class MainForm {
        TelegramProxy proxy;
        CancellationTokenSource proxyTask;
        bool linked, wasRunning;

        void InitTelegram() {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZapretControl");
            proxy = new TelegramProxy(root);
            Telegram.Source.Click += delegate {
                Open(TelegramProxy.Release, dir);
            };
            Telegram.Together.IsChecked = prefs.Telegram;
            Telegram.OpenApp.IsChecked = prefs.OpenTelegram;
            Telegram.Together.Click += delegate {
                prefs.Telegram = Telegram.Together.IsChecked == true;
                if (engine.Running && proxy.Running)
                    linked = prefs.Telegram;
                SavePrefs();
            };
            Telegram.OpenApp.Click += delegate {
                prefs.OpenTelegram = Telegram.OpenApp.IsChecked == true;
                SavePrefs();
            };
            Telegram.Power.Click += async delegate {
                if (proxyTask != null) {
                    proxyTask.Cancel();
                    return;
                }
                if (!proxy.Running) {
                    await StartTelegram(false);
                    return;
                }
                proxyTask = new CancellationTokenSource();
                ShowTelegram("Остановка…");
                try {
                    await Task.Run(() => proxy.Stop());
                    linked = false;
                } catch (Exception ex) { Error(ex); } finally { proxyTask.Dispose(); proxyTask = null; Refresh(); }
            };
            Telegram.Connect.Click += delegate {
                try {
                    proxy.Connect();
                    Tell("Подтверди подключение в Telegram.", false);
                } catch (Exception ex) { Error(ex); }
            };
        }

        void ShowTelegram(string stage) {
            bool waiting = proxyTask != null;
            bool running = proxy.Running;
            wasRunning = running;
            bool installed = proxy.Installed;
            Telegram.State.Text = stage ?? (running ? "Запущен" : installed ? "Остановлен" : "Не установлен");
            Telegram.Dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, waiting ? "Amber" : running ? "AccentText" : "Dim");
            Telegram.Power.Content = waiting ? "Отменить" : running ? "Остановить прокси" :
                installed ? "Запустить прокси" : "Установить и запустить";
            Telegram.Power.IsEnabled = waiting || !busy;
            Telegram.Connect.IsEnabled = running && !waiting;
            Telegram.Together.IsEnabled = Telegram.OpenApp.IsEnabled = installed && !waiting;
            Telegram.Details.Text = waiting ? "Дождись завершения операции." :
                running ? "Прокси принимает локальные подключения. Состояние связи с Telegram проверь в самом клиенте." :
                installed ? "Запусти прокси отдельно или включи совместный запуск со стратегией. Во время проверки стратегий прокси автоматически не запускается." :
                "Для Telegram нужен отдельный компонент Flowseal с GitHub (21 МБ). При установке проверим SHA-256. Прокси доступен только на этом ПК. Системные настройки прокси не меняются.";
        }

        async Task StartTelegram(bool withStrategy) {
            if (proxyTask != null || proxy.Running)
                return;
            if (Engine.IsAdmin()) {
                Tell("Для Telegram запусти Zapret Control обычным двойным щелчком. Права для стратегии приложение запросит отдельно.", true);
                return;
            }
            proxyTask = new CancellationTokenSource();
            var token = proxyTask.Token;
            try {
                if (!proxy.Installed) {
                    if (withStrategy)
                        throw new IOException("Открой раздел Telegram и установи TgWsProxy.");
                    ShowTelegram("Загрузка…");
                    await Task.Run(() => proxy.Install(token));
                }
                ShowTelegram("Запуск…");
                await Task.Run(() => proxy.Start(token));
                linked = withStrategy || (prefs.Telegram && engine.Running);
                if (prefs.OpenTelegram)
                    TelegramProxy.OpenClient("tg://");
                if (!withStrategy)
                    Tell("Прокси запущен. При первом подключении нажми «Подключить Telegram».", false);
            } catch (OperationCanceledException) {
                Tell(token.IsCancellationRequested ? "Запуск прокси отменён." : "Загрузка заняла слишком много времени. Повтори попытку.", true);
            } catch (Exception ex) {
                Tell("Telegram. " + ex.GetBaseException().Message, true);
            } finally {
                proxyTask.Dispose();
                proxyTask = null;
                Refresh();
            }
        }

        void EndLinkedProxy() {
            if (!linked)
                return;
            linked = false;
            try {
                proxy.Stop();
            } catch (Exception ex) { Error(ex); }
        }
    }
}
