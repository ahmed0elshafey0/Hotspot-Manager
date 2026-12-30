using System.Windows;
using HotspotManager.Services;

namespace HotspotManager;

public partial class App : System.Windows.Application
{
    private Engine.EngineLease? _engineLease;
    private SingleInstanceCoordinator? _instance;
    private HotspotManager.MainWindow? _readyWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args is ["--classifier-self-test"])
        {
            Shutdown(Engine.NativeClassifier.SelfTest().ConfigureAwait(false).GetAwaiter().GetResult() ? 0 : 2);
            return;
        }
        try
        {
            _instance = new SingleInstanceCoordinator(SingleInstanceCoordinator.ApplicationKey);
            if (!_instance.TryAcquire())
            {
                // A second launch requests activation without loading settings or starting network services.
                if (_instance.RequestActivation())
                {
                    Shutdown();
                    return;
                }
                // The original instance may have completed Exit while we were connecting.
                if (!_instance.TryAcquire())
                {
                    System.Windows.MessageBox.Show("RoutePilot is already running. Open it from the notification area.",
                        "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Information);
                    Shutdown();
                    return;
                }
            }

            _engineLease = Engine.EngineLease.TryAcquire();
            if (_engineLease == null)
            {
                System.Windows.MessageBox.Show("RoutePilot is already managing this computer in another session.\nمحرك الشبكة يعمل بالفعل في جلسة أخرى.",
                    "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Information);
                Shutdown();
                return;
            }
            _instance.StartListening(() => Dispatcher.BeginInvoke(new Action(() =>
            {
                // Requests arriving while the first window is initializing need no extra action.
                _readyWindow?.ShowFromTray();
            })));
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not verify that RoutePilot is the only running instance.\n" + ex.Message,
                "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        try
        {
            Engine.MeterCheckpoint.Recover(System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotspotManager"));
            var database = new DatabaseService();
            database.RecoverDeviceImport();
            database.CleanupImportStaging();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Cannot recover interrupted meter or device data. Check storage and restart RoutePilot.\n" +
                "تعذر استعادة بيانات الأجهزة. راجع التخزين وأعد تشغيل البرنامج.\n" + ex.Message,
                "RoutePilot", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        Services.ThemeService.Initialize();
        base.OnStartup(e);
        // Explicit startup is required so WPF never creates a window in a secondary process.
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        if (System.Reflection.Assembly.GetEntryAssembly() == typeof(App).Assembly) main.EnsureStartupRegistration();
        _readyWindow = main;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _readyWindow = null;
        _engineLease?.Dispose();
        _instance?.Dispose();
        _instance = null;
        base.OnExit(e);
    }
}
