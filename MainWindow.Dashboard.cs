using System.IO;
using IOPath = System.IO.Path;
using System.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using System.Windows.Data;
using Microsoft.Win32;
using System.Text;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using ComboBox = System.Windows.Controls.ComboBox;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;
using System.Windows.Shapes;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;
using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow : Window
{
    private void UpdateHomeDashboard(bool forceChartRefresh = false)
    {
        if (HomeConnectedCountText == null) return;
        var connected = _devices.Count(d => d.IsOnline);
        HomeConnectedCountText.Text = connected.ToString();
        HomeMonthlyUsageText.Text = FormatUsage(Math.Max(0, _quotaState.MonthlyUsedBytes));
        HomeSourceText.Text = (AdapterSelector?.SelectedItem as AdapterRow)?.Name ?? _selectedAdapter?.Name ?? "Not selected";
        var target = TargetAdapterSelector?.SelectedItem as AdapterRow;
        HomeTargetText.Text = target == null ? "Not selected" : $"{target.Name} • {target.NetworkType} • {target.Status} • {target.IPv4}";
        HomeHotspotStatusText.Text = HotspotStatusText?.Text ?? "Status unknown";
        HomeTrafficStatusText.Text = TrafficEngineStatusText?.Text ?? "Not started";
        HomeRoutingStatusText.Text = OutputModeCombo?.SelectedIndex switch
        {
            0 => "Wi-Fi hotspot",
            1 => _ethernetSharingActive ? "Ethernet sharing ON" : "Ethernet ICS (not active)",
            2 => _staticGateway.Active ? "Static gateway ON" : "Static gateway OFF",
            _ => "Not configured"
        };
        HomeOutputModeText.Text = OutputModeCombo?.SelectedIndex switch
        {
            0 => "Wi-Fi Hotspot",
            1 => _ethernetSharingActive ? "Ethernet Sharing (ICS) • active" : "Ethernet Sharing (ICS) • select adapters to begin",
            2 => $"Static Gateway (NAT) • {_staticGateway.Gateway ?? target?.IPv4 ?? "Select Ethernet"}",
            _ => "Choose a routing mode in Routing"
        };
        HomeConnectedDevicesGrid?.Items.Refresh();
        HomeConnectedDevicesEmptyText.Visibility = connected == 0 ? Visibility.Visible : Visibility.Collapsed;

        if (_databaseReady && (forceChartRefresh || DateTime.UtcNow - _lastHomeChartsRefreshUtc >= TimeSpan.FromSeconds(30)))
        {
            RefreshHomeChartData();
            _lastHomeChartsRefreshUtc = DateTime.UtcNow;
            DrawHomeDailyUsageChart();
            DrawHomeDeviceTrafficChart();
        }
    }

    private void HomeChartsCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        DrawHomeDailyUsageChart();
        DrawHomeDeviceTrafficChart();
    }

    private void RefreshHomeChartData()
    {
        _homeDailyUsagePoints.Clear();
        var today = DateTime.Today;
        for (var dayOffset = 6; dayOffset >= 0; dayOffset--)
        {
            var date = today.AddDays(-dayOffset);
            var usage = _database.GetUsageForLocalDay(date);
            _homeDailyUsagePoints.Add(new HomeDailyUsagePoint
            {
                Date = date,
                DownloadBytes = Math.Max(0, usage.DownloadBytes),
                UploadBytes = Math.Max(0, usage.UploadBytes)
            });
        }

        _homeDeviceTrafficSeries.Clear();
        var deviceUsage = _database.GetUsageByDevice(days: 7)
            .Where(d => d.TotalBytes > 0 && !string.IsNullOrWhiteSpace(d.MacAddress))
            .Take(5)
            .ToList();
        var palette = new[]
        {
            ThemeService.Brush("DownloadBrush"), ThemeService.Brush("UploadBrush"),
            ThemeService.Brush("SeriesPurpleBrush"), ThemeService.Brush("SeriesGoldBrush"),
            ThemeService.Brush("SeriesRoseBrush")
        };
        var nowLocal = DateTime.Now;
        var currentHour = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, nowLocal.Hour, 0, 0);
        var hours = Enumerable.Range(0, 24).Select(i => currentHour.AddHours(i - 23)).ToList();
        for (var index = 0; index < deviceUsage.Count; index++)
        {
            var item = deviceUsage[index];
            var hourlyRows = _database.GetHourlyUsage(hours: 24, deviceMac: item.MacAddress);
            var map = hourlyRows.GroupBy(row => new DateTime(row.HourLocal.Year, row.HourLocal.Month, row.HourLocal.Day, row.HourLocal.Hour, 0, 0))
                .ToDictionary(group => group.Key, group => group.Last().TotalBytes);
            var points = hours.Select(hour => (hour, map.GetValueOrDefault(hour))).ToList();
            _homeDeviceTrafficSeries.Add(new HomeDeviceTrafficSeries
            {
                DeviceName = string.IsNullOrWhiteSpace(item.DeviceName) ? item.MacAddress : item.DeviceName,
                MacAddress = item.MacAddress,
                SeriesBrush = palette[index % palette.Length],
                Points = points
            });
        }

        HomeDeviceTrafficLegend.Children.Clear();
        foreach (var series in _homeDeviceTrafficSeries)
        {
            var legend = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 12, 4), ToolTip = series.MacAddress };
            legend.Children.Add(new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = series.SeriesBrush, Margin = new Thickness(0, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            legend.Children.Add(new TextBlock { Text = series.DeviceName.Length > 22 ? series.DeviceName[..22] + "…" : series.DeviceName, Foreground = ThemeService.Brush("BodyBrush"), FontSize = 10, VerticalAlignment = VerticalAlignment.Center });
            HomeDeviceTrafficLegend.Children.Add(legend);
        }
    }

    private void DrawHomeDailyUsageChart()
    {
        if (HomeDailyUsageCanvas is null || HomeDailyUsageEmptyText is null) return;
        var canvas = HomeDailyUsageCanvas;
        canvas.Children.Clear();
        var width = canvas.ActualWidth;
        var height = canvas.ActualHeight;
        if (width < 100 || height < 80) return;
        var maxTotal = _homeDailyUsagePoints.Count == 0 ? 0 : _homeDailyUsagePoints.Max(p => p.TotalBytes);
        if (maxTotal <= 0)
        {
            HomeDailyUsageEmptyText.Visibility = Visibility.Visible;
            return;
        }
        HomeDailyUsageEmptyText.Visibility = Visibility.Collapsed;
        const double left = 45, right = 8, top = 8, bottom = 30;
        var plotWidth = Math.Max(20, width - left - right);
        var plotHeight = Math.Max(20, height - top - bottom);
        var downloadBrush = ThemeService.Brush("DownloadBrush");
        var uploadBrush = ThemeService.Brush("UploadBrush");
        for (var i = 0; i <= 4; i++)
        {
            var y = top + plotHeight * i / 4d;
            canvas.Children.Add(new System.Windows.Shapes.Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = ThemeService.Brush("EdgeBrush"), StrokeThickness = 1 });
            var value = maxTotal * (4 - i) / 4d;
            var label = new TextBlock { Text = FormatUsage((long)value), FontSize = 9, Foreground = ThemeService.Brush("MutedBrush") };
            Canvas.SetLeft(label, 0); Canvas.SetTop(label, Math.Max(0, y - 7)); canvas.Children.Add(label);
        }
        var step = plotWidth / Math.Max(1, _homeDailyUsagePoints.Count);
        var barWidth = Math.Min(34, step * 0.52);
        foreach (var (point, index) in _homeDailyUsagePoints.Select((point, index) => (point, index)))
        {
            var x = left + index * step + (step - barWidth) / 2;
            var downHeight = plotHeight * point.DownloadBytes / maxTotal;
            var upHeight = plotHeight * point.UploadBytes / maxTotal;
            if (downHeight > 0)
            {
                var bar = new System.Windows.Shapes.Rectangle { RadiusX = 4, RadiusY = 4, Width = barWidth, Height = downHeight, Fill = downloadBrush, ToolTip = $"{point.Date:ddd, dd MMM}\nDownload: {FormatUsage(point.DownloadBytes)}\nUpload: {FormatUsage(point.UploadBytes)}\nTotal: {FormatUsage(point.TotalBytes)}" };
                Canvas.SetLeft(bar, x); Canvas.SetTop(bar, top + plotHeight - downHeight); canvas.Children.Add(bar);
            }
            if (upHeight > 0)
            {
                var bar = new System.Windows.Shapes.Rectangle { RadiusX = 4, RadiusY = 4, Width = barWidth, Height = upHeight, Fill = uploadBrush, ToolTip = $"{point.Date:ddd, dd MMM}\nDownload: {FormatUsage(point.DownloadBytes)}\nUpload: {FormatUsage(point.UploadBytes)}\nTotal: {FormatUsage(point.TotalBytes)}" };
                Canvas.SetLeft(bar, x); Canvas.SetTop(bar, top + plotHeight - downHeight - upHeight); canvas.Children.Add(bar);
            }
            var label = new TextBlock { Text = point.Date.ToString("dd/MM", System.Globalization.CultureInfo.CurrentCulture), FontSize = 9, Foreground = ThemeService.Brush("MutedBrush") };
            Canvas.SetLeft(label, x - 5); Canvas.SetTop(label, top + plotHeight + 5); canvas.Children.Add(label);
        }
    }

    private void DrawHomeDeviceTrafficChart()
    {
        if (HomeDeviceTrafficCanvas is null || HomeDeviceTrafficEmptyText is null) return;
        var canvas = HomeDeviceTrafficCanvas;
        canvas.Children.Clear();
        var width = canvas.ActualWidth;
        var height = canvas.ActualHeight;
        if (width < 100 || height < 80) return;
        var maxValue = _homeDeviceTrafficSeries.SelectMany(s => s.Points).Select(p => p.Bytes).DefaultIfEmpty(0).Max();
        if (maxValue <= 0 || _homeDeviceTrafficSeries.Count == 0)
        {
            HomeDeviceTrafficEmptyText.Visibility = Visibility.Visible;
            return;
        }
        HomeDeviceTrafficEmptyText.Visibility = Visibility.Collapsed;
        const double left = 42, right = 8, top = 8, bottom = 28;
        var plotWidth = Math.Max(20, width - left - right);
        var plotHeight = Math.Max(20, height - top - bottom);
        for (var i = 0; i <= 4; i++)
        {
            var y = top + plotHeight * i / 4d;
            canvas.Children.Add(new System.Windows.Shapes.Line { X1 = left, X2 = width - right, Y1 = y, Y2 = y, Stroke = ThemeService.Brush("EdgeBrush"), StrokeThickness = 1 });
            var label = new TextBlock { Text = FormatUsage((long)(maxValue * (4 - i) / 4d)), FontSize = 9, Foreground = ThemeService.Brush("MutedBrush") };
            Canvas.SetLeft(label, 0); Canvas.SetTop(label, Math.Max(0, y - 7)); canvas.Children.Add(label);
        }
        var hourCount = _homeDeviceTrafficSeries.Max(s => s.Points.Count);
        var step = plotWidth / Math.Max(1, hourCount - 1);
        foreach (var series in _homeDeviceTrafficSeries)
        {
            var points = new PointCollection();
            for (var index = 0; index < series.Points.Count; index++)
            {
                var x = left + index * step;
                var y = top + plotHeight - (plotHeight * series.Points[index].Bytes / maxValue);
                points.Add(new Point(x, y));
            }
            if (points.Count >= 2)
                canvas.Children.Add(new System.Windows.Shapes.Polyline { Points = points, StrokeLineJoin = PenLineJoin.Round, Stroke = series.SeriesBrush, StrokeThickness = 2, ToolTip = series.DeviceName, SnapsToDevicePixels = true });
        }
        for (var i = 0; i < hourCount; i += 4)
        {
            if (_homeDeviceTrafficSeries.Count == 0 || i >= _homeDeviceTrafficSeries[0].Points.Count) continue;
            var label = new TextBlock { Text = _homeDeviceTrafficSeries[0].Points[i].Hour.ToString("HH:mm"), FontSize = 9, Foreground = ThemeService.Brush("MutedBrush") };
            Canvas.SetLeft(label, Math.Max(left, left + i * step - 12)); Canvas.SetTop(label, top + plotHeight + 5); canvas.Children.Add(label);
        }
    }
}
