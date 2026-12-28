using System.Windows;
using HotspotManager.Services;

namespace HotspotManager;

public partial class App : System.Windows.Application
{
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
                    System.Windows.MessageBox.Show("Hotspot Manager is already running. Open it from the notification area.",
                        "Hotspot Manager", MessageBoxButton.OK, MessageBoxImage.Information);
                    Shutdown();
                    return;
                }
            }

            _instance.StartListening(() => Dispatcher.BeginInvoke(new Action(() =>
            {
                // Requests arriving while the first window is initializing need no extra action.
                _readyWindow?.ShowFromTray();
            })));
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Could not verify that Hotspot Manager is the only running instance.\n" + ex.Message,
                "Hotspot Manager", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        Services.ThemeService.Initialize();
        base.OnStartup(e);
        // Explicit startup is required so WPF never creates a window in a secondary process.
        var main = new MainWindow();
        MainWindow = main;
        main.Show();
        _readyWindow = main;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _readyWindow = null;
        _instance?.Dispose();
        _instance = null;
        base.OnExit(e);
    }
}
