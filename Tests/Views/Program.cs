using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HotspotManager;

internal static class ViewChecks
{
    [STAThread]
    public static void Main()
    {
        // The real window initializes per-user storage. Only run on the disposable CI desktop.
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") throw new InvalidOperationException("CI only");
        var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var assembly = typeof(MainWindow).Assembly;
        var theme = assembly.GetType("HotspotManager.Services.ThemeService", true);
        theme.GetMethod("Initialize").Invoke(null, null);
        var window = new MainWindow();
        var nav = (ListBox)window.FindName("MainTabControl");
        var pages = new[] { "Home", "Hotspot", "Devices", "Reports", "WebsiteBlocking" };
        window.Show();
        foreach (var mode in new[] { "Dark", "Light" })
        {
            if (mode == "Light") theme.GetMethod("Toggle").Invoke(null, null);
            foreach (var (width, height) in new[] { (1366, 768), (1000, 620) })
            {
                window.Width = width;
                window.Height = height;
                for (int i = 0; i < pages.Length; i++)
                {
                    nav.SelectedIndex = i;
                    window.UpdateLayout();
                    var view = (Grid)window.FindName(pages[i] + "ContentGrid");
                    if (!view.IsVisible || view.ActualWidth < 600 || view.ActualHeight < 350)
                        throw new InvalidOperationException(pages[i] + " has no usable layout");
                    var frame = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                    frame.Render((Visual)window.Content);
                    Console.WriteLine($"{mode} {width} {pages[i]} rendered");
                }
            }
        }
        Console.WriteLine("20 WPF view checks passed");
        typeof(MainWindow).GetMethod("ExitFromTray", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, null);
        app.Shutdown();
    }
}
