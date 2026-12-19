using System.Windows;

namespace RceGameHub;

public partial class App : Application
{
    const string MutexName = "RceGameHub.SingleInstance";
    const string ShowEventName = "RceGameHub.Show";
    Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        // één exemplaar: een tweede start haalt het bestaande venster naar voren
        // (testexemplaren met --lang= mogen ernaast draaien)
        if (!e.Args.Any(a => a.StartsWith("--lang=")))
        {
            _mutex = new Mutex(true, MutexName, out var first);
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            if (!first)
            {
                show.Set();
                Environment.Exit(0);
            }
            new Thread(() =>
            {
                while (show.WaitOne())
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (MainWindow is not { } w) return;
                        if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                        w.Activate();
                    });
            }) { IsBackground = true }.Start();
        }

        DispatcherUnhandledException += (_, ex) =>
        {
            StateStore.Log(ex.Exception.ToString());
            MessageBox.Show(ex.Exception.Message, "RCE Game Hub", MessageBoxButton.OK, MessageBoxImage.Warning);
            ex.Handled = true;
        };
        base.OnStartup(e);
    }
}
