using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;

namespace ZapretControl {
    public partial class MainForm {
        async Task Toggle() {
            if (busy || download != null || !ready)
                return;
            if (engine.Running) {
                busy = true;
                Refresh();
                try {
                    await engine.StopCurrent();
                } catch (Exception ex) { Error(ex); } finally { engine.Stop(); EndLinkedProxy(); busy = false; Refresh(); }
                return;
            }
            if (Home.ChosenStrategy == null || !Saved())
                return;
            busy = true;
            Message.Visibility = Visibility.Collapsed;
            Home.ClearFilters();
            Refresh();
            try {
                string file = Home.ChosenStrategy.PathName;
                await engine.Authorize();
                await Task.Run(() => engine.Start(file));
                if (prefs.Telegram) {
                    if (proxy.Running)
                        linked = true;
                    else
                        await StartTelegram(true);
                }
            } catch (Exception ex) { if (!engine.Running) engine.Stop(); Error(ex); } finally { busy = false; Refresh(); }
        }
        void CancelTest() {
            if (test == null)
                return;
            test.Cancel();
            Home.Test.IsEnabled = false;
            Home.TestTitle.Text = "Остановка…";
        }
        async Task TestStrategies(bool single) {
            if (!ready || Locked || !Saved())
                return;
            test = new CancellationTokenSource();
            busy = true;
            var token = test.Token;
            Message.Visibility = Visibility.Collapsed;
            Home.ClearFilters();
            Refresh();
            try {
                var conflict = await Task.Run(() => engine.Conflict());
                if (conflict != null)
                    throw new Exception(conflict);
                await engine.Authorize();
                token.ThrowIfCancellationRequested();
                var items = single ? new[] { Home.ChosenStrategy } : Home.Items.ToArray();
                var encoding = new UTF8Encoding(false);
                var header = "Проверка стратегий: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + Environment.NewLine + "Сервер: " + Picker.Title + Environment.NewLine +
                    "HTTP, TLS 1.2, TLS 1.3 и ping. Ответ сервера не гарантирует работу видео и голосовой связи." + Environment.NewLine + Environment.NewLine;
                token.ThrowIfCancellationRequested();
                File.WriteAllText(report, header, encoding);
                Home.SetScope(Picker.Title);
                foreach (var item in Home.Items)
                    item.SetResult("");
                for (int i = 0; i < items.Length; i++) {
                    token.ThrowIfCancellationRequested();
                    var item = items[i];
                    Home.SetProgress(Home.Items.IndexOf(item));
                    if (single)
                        Home.State.Text = "Проверка  1 / 1";
                    string summary, details = "";
                    try {
                        await Task.Run(() => engine.Start(item.PathName));
                        token.ThrowIfCancellationRequested();
                        summary = await Task.Run(() => engine.Probe(server, token));
                        details = engine.ProbeDetails + Environment.NewLine;
                    } catch (OperationCanceledException) { item.SetResult("Отменено"); summary = "Отменено"; } catch (Exception ex) { summary = "Ошибка: " + ex.Message; }
                    await engine.StopCurrent();
                    token.ThrowIfCancellationRequested();
                    item.SetResult(summary);
                    File.AppendAllText(report, item.Id + "  |  " + summary + Environment.NewLine + details + Environment.NewLine, encoding);
                }
                Tell("Проверка завершена. " + Picker.Title + ". Подробности доступны в отчёте.", false);
            } catch (OperationCanceledException) { Tell("Проверка отменена. Завершённые результаты сохранены.", false); } catch (Exception ex) { Error(ex); } finally {
                try {
                    engine.Stop();
                } catch (Exception ex) { Error(ex); }
                test.Dispose();
                test = null;
                busy = false;
                Refresh();
                Home.Reveal();
            }
        }
    }
}
