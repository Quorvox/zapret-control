using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Reflection;

[assembly: AssemblyTitle("Zapret Control")]
[assembly: AssemblyProduct("Zapret Control")]
[assembly: AssemblyVersion("2.2.0.0")]
[assembly: AssemblyFileVersion("2.2.0.0")]

namespace ZapretControl {
    internal static class Program {
        [STAThread]
        static void Main(string[] args) {
            if (args.Length == 2 && args[0] == "--strategy-host") {
                try {
                    StrategySession.Host(args[1]).GetAwaiter().GetResult();
                } catch (Exception) { Environment.ExitCode = 1; }
                return;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async delegate {
                try {
                    string dir = Installer.DataDir();
                    Directory.CreateDirectory(dir);
                    var prefs = Preferences.Load(dir);
                    Theme.Apply(prefs.Light);
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Styles.xaml", UriKind.Relative) });
                    Splash splash = new Splash();
                    splash.Show();
                    var clock = Stopwatch.StartNew();
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    MainForm main = new MainForm(dir, prefs);
                    if (clock.ElapsedMilliseconds < 950)
                        await Task.Delay(950 - (int)clock.ElapsedMilliseconds);
                    app.MainWindow = main;
                    app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                    main.Show();
                    splash.Close();
                    main.Activate();
                    await main.HandleArgs(args);
                } catch (Exception ex) {
                    MessageBox.Show(ex.GetBaseException().Message, "Zapret Control", MessageBoxButton.OK, MessageBoxImage.Warning);
                    app.Shutdown(1);
                }
            };
            app.Run();
        }
    }
}
