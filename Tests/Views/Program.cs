using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HotspotManager;

internal static class ViewChecks
{
    private static void CheckTables(MainWindow window)
    {
        string[] names = ["HomeConnectedDevicesGrid", "DevicesGrid", "AllDevicesGrid", "SessionsReportGrid",
            "EventsReportGrid", "SiteVisitsReportGrid", "QuotaAlertsReportGrid", "UsageByDeviceReportGrid",
            "TopDomainsReportGrid", "WebsiteBlockRulesGrid"];
        int count = 0;
        foreach (var name in names)
        {
            var table = (DataGrid)window.FindName(name);
            var header = new System.Windows.Controls.Primitives.DataGridColumnHeader { Style = table.ColumnHeaderStyle };
            if (header.HorizontalContentAlignment != HorizontalAlignment.Center ||
                header.VerticalContentAlignment != VerticalAlignment.Center)
                throw new InvalidOperationException(name + " header alignment");
            foreach (var column in table.Columns.OfType<DataGridTextColumn>())
            {
                var text = new TextBlock { Style = column.ElementStyle };
                if (text.TextAlignment != TextAlignment.Center || text.VerticalAlignment != VerticalAlignment.Center)
                    throw new InvalidOperationException(name + " alignment: " + column.Header);
                count++;
            }
            foreach (var column in table.Columns.OfType<DataGridTemplateColumn>())
            {
                var root = (FrameworkElement)column.CellTemplate.LoadContent();
                var centered = root is TextBlock label ? label.TextAlignment == TextAlignment.Center :
                    root.HorizontalAlignment == HorizontalAlignment.Center;
                if (!centered || root.VerticalAlignment != VerticalAlignment.Center)
                    throw new InvalidOperationException(name + " template alignment: " + column.Header);
                count++;
            }
        }
        Console.WriteLine($"Alignment passed for {count} columns in {names.Length} tables");
    }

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
            CheckTables(window);
            if (mode == "Dark")
            {
                string[] allowed = ["#FF222831", "#FF393E46", "#FF948979", "#FFDFD0B8", "#FFFFFFFF", "#FF000000"];
                foreach (var key in app.Resources.Keys.OfType<string>().Where(k => k.EndsWith("Brush")))
                {
                    var hex = ((SolidColorBrush)app.Resources[key]).Color.ToString();
                    if (key is "NegativeBrush" or "CautionBrush" ? hex != "#FFAE445A" : !allowed.Contains(hex))
                        throw new InvalidOperationException($"Unexpected dark brush {key} {hex}");
                }
                Console.WriteLine("Dark palette passed");
            }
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
