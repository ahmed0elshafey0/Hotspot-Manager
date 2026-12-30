using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HotspotManager;
using HotspotManager.Models;

// Only render the two production cell templates with synthetic data.
// Do not capture a desktop, live names, addresses or policy settings.
internal static class QuotaPreview
{
    internal static void Render(MainWindow window)
    {
        var folder = Environment.GetEnvironmentVariable("RUNNER_TEMP");
        if (string.IsNullOrEmpty(folder)) return;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Background = (Brush)window.FindResource("PanelBrush") };
        foreach (var (table, label) in new[] { ("HomeConnectedDevicesGrid","Overview"), ("AllDevicesGrid","Devices") })
        {
            var grid = (DataGrid)window.FindName(table);
            var template = grid.Columns.OfType<DataGridTemplateColumn>().Single(c => c.SortMemberPath == "QuotaPercent").CellTemplate;
            var cells = new StackPanel { Width = 260, Margin = new Thickness(8) };
            panel.Children.Add(cells);
            cells.Children.Add(new TextBlock { Text = label, Foreground = (Brush)window.FindResource("TextBrush"),
                FontWeight = FontWeights.SemiBold, FontSize = 16, TextAlignment = TextAlignment.Center, Margin = new Thickness(0,6,0,12) });
            foreach (int? value in new int?[] { 0, 24, 65, 92, 100, 42, null })
                cells.Children.Add(new ContentPresenter { ContentTemplate = template, Height = 42,
                    Content = new DeviceRow { QuotaPercent = value, UsesGroupQuota = value == 42, MonthlyUsageText = "17.27 MB" } });
        }
        panel.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
        panel.UpdateLayout();
        var image = new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth*1.5), (int)Math.Ceiling(panel.ActualHeight*1.5),
            144,144,PixelFormats.Pbgra32);
        image.Render(panel);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(Path.Combine(folder,"quota-preview.png"));
        png.Save(stream);
    }
}
