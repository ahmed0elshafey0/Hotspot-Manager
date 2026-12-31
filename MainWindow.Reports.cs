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
    private void ClearDeviceVisits_Click(object sender, RoutedEventArgs e)
    {
        if (SiteVisitsReportGrid.SelectedItem is SiteVisitReportRow row && !string.IsNullOrWhiteSpace(row.MacAddress))
            ClearVisitHistory(row.MacAddress);
        else if (!string.IsNullOrWhiteSpace(GetReportDeviceFilterMac()))
            ClearVisitHistory(GetReportDeviceFilterMac());
        else ThemedMessageDialog.Show("Select a visit or filter by a device first.", "Site visits", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ClearAllVisits_Click(object sender, RoutedEventArgs e) => ClearVisitHistory(null);

    private void ClearVisitHistory(string? mac)
    {
        if (!_databaseReady) return;
        var scope = mac == null ? "ALL devices" : mac;
        if (ThemedMessageDialog.Show($"Permanently delete all recorded site visits for {scope}, including dates outside the current filters? Devices and quotas will be kept.",
            "Clear browsing history", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            _database.ClearSiteVisits(mac);
            RefreshReportsData();
            UpdateHomeDashboard();
        }
        catch (Exception ex) { ThemedMessageDialog.Show(ex.Message, "Could not clear visits", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    // Compare the actual instant, even during a DST overlap or two events within a second.
    internal static void NewestRequestsFirst(DataGrid grid)
    {
        if (!grid.Items.CanSort || grid.Columns.Count==0) return;
        using (grid.Items.DeferRefresh())
        {
            grid.Items.SortDescriptions.Clear();
            grid.Items.SortDescriptions.Add(new(nameof(SiteVisitReportRow.RequestedUtc), ListSortDirection.Descending));
            grid.Items.SortDescriptions.Add(new(nameof(SiteVisitReportRow.Id), ListSortDirection.Descending));
        }
        foreach (var column in grid.Columns)
            column.SortDirection = column.SortMemberPath==nameof(SiteVisitReportRow.RequestedUtc)
                ? ListSortDirection.Descending : null;
    }

    private void RefreshReports_Click(object sender, RoutedEventArgs e)
    {
        if (ReportsTabs.SelectedIndex==2) NewestRequestsFirst(SiteVisitsReportGrid);
        RefreshReportsData();
    }

    private void RefreshReportsData()
    {
        if (!_databaseReady || SessionsReportGrid is null) return;
        try
        {
            // Keep source rows in memory so search/filter operations are immediate and CSV
            // exports use exactly the same filtered records shown in each report grid.
            ReloadDateSensitiveReportData();
            PopulateReportDeviceFilter();
            PopulateReportValueFilter();
            ApplyReportFilters();

            var todayLocalStart = DateTime.Now.Date;
            var todayUtcStart = todayLocalStart.ToUniversalTime();
            ReportSessionsCountText.Text = _database.GetSessionCountSince(todayUtcStart).ToString("N0");
            ReportEventsCountText.Text = _database.GetEventCountSince(todayUtcStart).ToString("N0");
            ReportSiteVisitsCountText.Text = _database.GetSiteVisitCountSince(todayUtcStart).ToString("N0");
            ReportQuotaAlertsCountText.Text = _database.GetQuotaAlertCountSince(todayUtcStart).ToString("N0");
            var dailyUsage = _database.GetUsageForLocalDay(DateTime.Today);
            ReportDailyUsageText.Text = FormatUsage(dailyUsage.DownloadBytes + dailyUsage.UploadBytes);
            ReportDailyUsageBreakdownText.Text = $"↓ {FormatUsage(dailyUsage.DownloadBytes)}  •  ↑ {FormatUsage(dailyUsage.UploadBytes)}";
            var topDomain = _database.GetTopDomains(days: 1, limit: 1).FirstOrDefault();
            TopDomainIcon.Visibility = VisibleIf(topDomain != null);
            ReportTopDomainText.Text = topDomain?.Domain ?? UiLanguage.Display("No data yet");
            ReportTopDomainText.ToolTip = topDomain?.Domain ?? UiLanguage.Display("No DNS observations today");
            ReportTopDomainCountText.Message = topDomain is null ? "No DNS observations today" : $"{topDomain.QueryCount:N0} site events today";
            _lastReportsRefreshUtc = DateTime.UtcNow;
            DrawUsageChart();
        }
        catch (Exception ex)
        {
            ManagementStatusText.Message = "Could not refresh reports: " + ex.Message;
        }
    }

    private System.Windows.Controls.TextBox? ReportDeviceSearch =>
        ReportDeviceFilterCombo.Template?.FindName("DeviceQuery", ReportDeviceFilterCombo) as System.Windows.Controls.TextBox;

    private void OpenReportDeviceSearch(object sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (ReportDeviceFilterCombo.IsDropDownOpen) ReportDeviceSearch?.Focus();
        }));

    private void CloseReportDeviceSearch(object sender, EventArgs e) => ReportDeviceSearch?.Clear();

    private void ReportDeviceQueryChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.TextBox input || input.Tag != ReportDeviceFilterCombo) return;
        var term = input.Text.Trim();
        var matches = _allDevices.Where(d=>d.MatchesSearch(term)).Select(d=>d.MacAddress).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (ComboBoxItem item in ReportDeviceFilterCombo.Items)
            item.Visibility = VisibleIf(item.Tag is not string mac || mac.Length == 0 || matches.Contains(mac)
                || item.Content.ToString()!.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private void ToggleReportFilters(object sender, RoutedEventArgs e)
    {
        var expand = ReportFilterPanel.Visibility != Visibility.Visible;
        ReportFilterPanel.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        FilterArrow.Text = expand ? "\uE70E" : "\uE70D";
    }

    private void ReportFilters_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializingReportFilters) return;
        if (ReferenceEquals(sender, ReportDeviceFilterCombo) || ReferenceEquals(sender, ReportFromDatePicker) || ReferenceEquals(sender, ReportToDatePicker))
        {
            ReloadDateSensitiveReportData();
            PopulateReportValueFilter();
        }
        ApplyReportFilters();
    }

    private List<TopDomainReportRow>? _uncappedDomainRanks;
    private List<SiteVisitReportRow>? _blockedWindow;
    private List<TopDomainReportRow> _visibleDomainRanks = new();

    private void ReloadDateSensitiveReportData()
    {
        if (!_databaseReady || ReportDeviceFilterCombo is null) return;
        var from = ReportFromDatePicker?.SelectedDate?.Date;
        var to = ReportToDatePicker?.SelectedDate?.Date;
        if (from.HasValue && to.HasValue && from.Value > to.Value) return;
        var mac = GetReportDeviceFilterMac();
        _allSessionReportRows = _database.GetSessionReports(DatabaseService.SessionRows, from, to, mac);
        _allEventReportRows = _database.GetEventReports(DatabaseService.EventRows, from, to, mac);
        _allSiteVisitReportRows = _database.GetSiteVisitReports(DatabaseService.RequestRows, from, to, mac);
        _blockedWindow = null;
        _uncappedDomainRanks = _allSiteVisitReportRows.Count == DatabaseService.RequestRows ? _database.RankedDomains(from,to,mac) : null;
        _allQuotaAlertReportRows = _database.GetQuotaAlertReports(DatabaseService.AlertRows, from, to, mac);
        _allUsageByDeviceReportRows = _database.GetUsageByDevice(30, mac, from, to);
        _hourlyUsageReportRows = _database.GetHourlyUsage(24, mac, from, to);
    }

    private void ReportPeriod_Click(object sender, RoutedEventArgs e)
    {
        var today = DateTime.Today;
        var month = new DateTime(today.Year, today.Month, 1);
        var (from, to) = ((FrameworkElement)sender).Tag switch
        {
            "1" => (today.AddDays(-1), today.AddDays(-1)),
            "2" => (today.AddDays(-6), today),
            "3" => (today.AddDays(-29), today),
            "4" => (month, today),
            "5" => (month.AddMonths(-1), month.AddDays(-1)),
            _ => (today, today)
        };
        _initializingReportFilters = true;
        try { ReportFromDatePicker.SelectedDate = from; ReportToDatePicker.SelectedDate = to; }
        finally { _initializingReportFilters = false; }
        ReloadDateSensitiveReportData();
        PopulateReportValueFilter(selectAll: true);
        ApplyReportFilters();
    }

    private void ClearReportFilters_Click(object sender, RoutedEventArgs e)
    {
        _initializingReportFilters = true;
        try
        {
            ReportSearchBox.Clear();
            ReportFromDatePicker.SelectedDate = null;
            ReportToDatePicker.SelectedDate = null;
            if (ReportDeviceFilterCombo.Items.Count > 0) ReportDeviceFilterCombo.SelectedIndex = 0;
            PopulateReportValueFilter(selectAll: true);
        }
        finally { _initializingReportFilters = false; }
        ReloadDateSensitiveReportData();
        ApplyReportFilters();
    }

    private string GetReportDeviceFilterMac() => (ReportDeviceFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
    private string GetReportValueFilter() => (ReportValueFilterCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
    private string GetReportSearchText() => ReportSearchBox?.Text?.Trim() ?? "";

    private void PopulateReportDeviceFilter()
    {
        if (ReportDeviceFilterCombo is null || ReportDeviceFilterCombo.IsDropDownOpen) return;
        var selectedMac = GetReportDeviceFilterMac();
        _initializingReportFilters = true;
        try
        {
            ReportDeviceFilterCombo.Items.Clear();
            ReportDeviceFilterCombo.Items.Add(new ComboBoxItem { Content = UiLanguage.Display("All devices"), Tag = "" });
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in _database.GetDevices())
            {
                if (string.IsNullOrWhiteSpace(d.MacAddress)) continue;
                var reportDeviceName = !string.IsNullOrWhiteSpace(d.UserAlias)
                    ? d.UserAlias
                    : !string.IsNullOrWhiteSpace(d.DetectedName)
                        ? d.DetectedName
                        : d.MacAddress;
                map[d.MacAddress] = reportDeviceName;
            }
            foreach (var r in _allSessionReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var r in _allEventReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var r in _allSiteVisitReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var r in _allQuotaAlertReportRows) if (!string.IsNullOrWhiteSpace(r.MacAddress)) map[r.MacAddress] = PreferReportName(map, r.MacAddress, r.DeviceName);
            foreach (var item in map.OrderBy(kv => kv.Value == kv.Key || DeviceRow.UnknownName(kv.Value))
                .ThenBy(kv => kv.Value, StringComparer.CurrentCultureIgnoreCase).ThenBy(kv => kv.Key))
                ReportDeviceFilterCombo.Items.Add(new ComboBoxItem { Content = $"{item.Value} ({item.Key})", Tag = item.Key });
            ReportDeviceFilterCombo.SelectedIndex = 0;
            if (!string.IsNullOrWhiteSpace(selectedMac))
                for (int i = 1; i < ReportDeviceFilterCombo.Items.Count; i++)
                    if (string.Equals((ReportDeviceFilterCombo.Items[i] as ComboBoxItem)?.Tag?.ToString(), selectedMac, StringComparison.OrdinalIgnoreCase)) { ReportDeviceFilterCombo.SelectedIndex = i; break; }
        }
        finally { _initializingReportFilters = false; }
    }

    private static string PreferReportName(Dictionary<string, string> map, string mac, string proposed)
    {
        if (!map.TryGetValue(mac, out var prior) || string.IsNullOrWhiteSpace(prior) || prior.Equals(mac, StringComparison.OrdinalIgnoreCase))
            return string.IsNullOrWhiteSpace(proposed) ? mac : proposed;
        return prior;
    }

    private void PopulateReportValueFilter(bool selectAll = false)
    {
        if (ReportValueFilterCombo is null || ReportsTabs is null) return;
        var selectedValue = GetReportValueFilter();
        var values = ReportsTabs.SelectedIndex switch
        {
            0 => _allSessionReportRows.Select(r => r.Result),
            1 => _allEventReportRows.Select(r => r.EventType),
            2 => _allSiteVisitReportRows.SelectMany(r => new[] { r.Outcome, r.DetectionMethod }),
            3 => _allQuotaAlertReportRows.SelectMany(r => new[] { r.Period, r.Level }),
            _ => Enumerable.Empty<string>()
        };
        _initializingReportFilters = true;
        try
        {
            // A block can be older than the last 10,000 mixed requests.
            if (ReportsTabs.SelectedIndex==2 && _allSiteVisitReportRows.Count==DatabaseService.RequestRows)
                values=values.Append("Blocked");
            ReportValueFilterCombo.Items.Clear();
            ReportValueFilterCombo.Items.Add(new ComboBoxItem { Content = UiLanguage.Display("All values"), Tag = "" });
            foreach (var value in values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v, StringComparer.OrdinalIgnoreCase))
                ReportValueFilterCombo.Items.Add(new ComboBoxItem { Content = UiLanguage.Display(value), Tag = value });
            ReportValueFilterLabel.Message = ReportsTabs.SelectedIndex switch { 0 => "Session result", 1 => "Event type", 2 => "Status / method", 3 => "Cycle / alert level", _ => "Type / level" };
            ReportValueFilterCombo.SelectedIndex = 0;
            if (!selectAll && !string.IsNullOrWhiteSpace(selectedValue))
                for (int i = 1; i < ReportValueFilterCombo.Items.Count; i++)
                    if (string.Equals((ReportValueFilterCombo.Items[i] as ComboBoxItem)?.Tag?.ToString(), selectedValue, StringComparison.OrdinalIgnoreCase)) { ReportValueFilterCombo.SelectedIndex = i; break; }
        }
        finally { _initializingReportFilters = false; }
    }

    private void ApplyReportFilters()
    {
        if (SessionsReportGrid is null || ReportSearchBox is null || ReportDeviceFilterCombo is null || ReportValueFilterCombo is null) return;
        var search = GetReportSearchText();
        var mac = GetReportDeviceFilterMac();
        var valueFilter = GetReportValueFilter();
        var from = ReportFromDatePicker?.SelectedDate?.Date;
        var to = ReportToDatePicker?.SelectedDate?.Date;
        var count = (search.Length > 0 ? 1 : 0) + (mac.Length > 0 ? 1 : 0) +
            (valueFilter.Length > 0 ? 1 : 0) + (from.HasValue || to.HasValue ? 1 : 0);
        FilterCount.Text = count == 0 ? "" : $" ({count})";
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            FilterCount.Text = " (!)";
            ReportFilterStatusText.Message = "From date must be on or before To date.";
            ReportFilterStatusText.Visibility = Visibility.Visible;
            return;
        }
        ReportFilterStatusText.Visibility = Visibility.Collapsed;
        ReportFilterStatusText.Message = "";

        // SQL has already matched sessions overlapping the period, including those
        // starting the previous day. Keep full session times and totals in the rows.
        _filteredSessionReportRows = _allSessionReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && SearchMatch(search, r.DeviceName, r.IpAddress, r.MacAddress, r.Started, r.Ended, r.Duration, r.Download, r.Upload, r.Total, r.Result) && (ReportsTabs.SelectedIndex != 0 || ValueMatch(0, valueFilter, r.Result))).ToList();
        _filteredEventReportRows = _allEventReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Timestamp, from, to) && SearchMatch(search, r.Timestamp, r.DeviceName, r.MacAddress, r.EventType, r.Details) && (ReportsTabs.SelectedIndex != 1 || ValueMatch(1, valueFilter, r.EventType))).ToList();
        bool blockedOnly=ReportsTabs.SelectedIndex==2 && valueFilter=="Blocked";
        var requests=_allSiteVisitReportRows;
        if(blockedOnly && requests.Count==DatabaseService.RequestRows)
            requests=_blockedWindow??=_database.GetSiteVisitReports(DatabaseService.RequestRows,from,to,mac,true);
        _filteredSiteVisitReportRows = requests.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Timestamp, from, to) && SearchMatch(search, r.Timestamp, r.DeviceName, r.MacAddress, r.IpAddress, r.Domain, r.DetectionMethod, r.Outcome, UiLanguage.Display(r.Outcome), UiLanguage.Display(r.DetectionMethod)) && (ReportsTabs.SelectedIndex != 2 || ValueMatch(2, valueFilter, r.DetectionMethod, r.Outcome))).ToList();
        _filteredQuotaAlertReportRows = _allQuotaAlertReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && DateMatch(r.Timestamp, from, to) && SearchMatch(search, r.Timestamp, r.DeviceName, r.MacAddress, r.Period, r.Level, r.Used, r.Limit, r.Message) && (ReportsTabs.SelectedIndex != 3 || ValueMatch(3, valueFilter, r.Period, r.Level))).ToList();
        _filteredUsageByDeviceReportRows = _allUsageByDeviceReportRows.Where(r => DeviceMatch(r.MacAddress, mac) && SearchMatch(search, r.DeviceName, r.MacAddress, r.Download, r.Upload, r.Total)).ToList();
        _filteredHourlyUsageReportRows = _hourlyUsageReportRows.Where(r => (!from.HasValue || r.HourLocal.Date >= from.Value) && (!to.HasValue || r.HourLocal.Date <= to.Value)).ToList();

        Controls.TableRows.Replace(SessionsReportGrid, _filteredSessionReportRows);
        Controls.TableRows.Replace(EventsReportGrid, _filteredEventReportRows);
        Controls.TableRows.Replace(SiteVisitsReportGrid, _filteredSiteVisitReportRows);
        if (SiteVisitsReportGrid.Items.SortDescriptions.Count==0) NewestRequestsFirst(SiteVisitsReportGrid);
        Controls.TableRows.Replace(QuotaAlertsReportGrid, _filteredQuotaAlertReportRows);
        Controls.TableRows.Replace(UsageByDeviceReportGrid, _filteredUsageByDeviceReportRows);
        // Text and method filters match localized detail rows. Never replace a filtered set with unfiltered ranks.
        bool detailFilter = search.Length>0 || (ReportsTabs.SelectedIndex==2 && valueFilter.Length>0);
        _visibleDomainRanks = !detailFilter && _uncappedDomainRanks!=null
            ? _uncappedDomainRanks : BuildTopDomainsFromFilteredVisits(_filteredSiteVisitReportRows);
        Controls.TableRows.Replace(TopDomainsReportGrid, _visibleDomainRanks);
        if (detailFilter && requests.Count==DatabaseService.RequestRows)
        {
            ReportFilterStatusText.Message = blockedOnly
                ? T("Search covers the latest 10,000 blocked requests in this period.",
                    "يشمل البحث أحدث ١٠٬٠٠٠ طلب محظور خلال الفترة المحددة.")
                : T("Search covers the latest 10,000 site requests in this period.",
                "يشمل البحث أحدث ١٠٬٠٠٠ طلب موقع خلال الفترة المحددة.");
            ReportFilterStatusText.Visibility = Visibility.Visible;
        }
        DrawUsageChart();
    }

    private static List<TopDomainReportRow> BuildTopDomainsFromFilteredVisits(IEnumerable<SiteVisitReportRow> visits)
    {
        return visits
            .Where(v => !string.IsNullOrWhiteSpace(v.Domain))
            .GroupBy(v => v.Domain.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new TopDomainReportRow
            {
                Domain = g.OrderBy(v => v.Domain, StringComparer.OrdinalIgnoreCase).First().Domain,
                QueryCount = g.Count(),
                DeviceCount = g.Select(v => v.MacAddress).Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                LastSeen = g.OrderByDescending(v => v.RequestedUtc).ThenByDescending(v=>v.Id).First().Timestamp
            })
            .OrderByDescending(r => r.QueryCount)
            .ThenBy(r => r.Domain, StringComparer.OrdinalIgnoreCase)
            .Take(100)
            .ToList();
    }

    private static bool DeviceMatch(string rowMac, string selectedMac) => string.IsNullOrWhiteSpace(selectedMac) || rowMac.Equals(selectedMac, StringComparison.OrdinalIgnoreCase);
    private static bool SearchMatch(string search, params string[] fields) => string.IsNullOrWhiteSpace(search) || fields.Any(f => (f ?? "").Contains(search, StringComparison.OrdinalIgnoreCase));
    private static bool ValueMatch(int reportIndex, string selected, params string[] values)
    {
        if (string.IsNullOrWhiteSpace(selected)) return true;
        if (reportIndex is 0 or 1 or 2) return values.Any(v => v.Equals(selected, StringComparison.OrdinalIgnoreCase));
        if (reportIndex == 3) return values.Any(v => v.Equals(selected, StringComparison.OrdinalIgnoreCase));
        return true;
    }
    private static bool DateMatch(string timestamp, DateTime? from, DateTime? to)
    {
        if (!from.HasValue && !to.HasValue) return true;
        if (!DateTime.TryParse(timestamp, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed)) return false;
        var date = parsed.Date;
        return (!from.HasValue || date >= from.Value) && (!to.HasValue || date <= to.Value);
    }

    private void UsageChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawUsageChart();

    private void DrawUsageChart()
    {
        if (UsageChartCanvas is null || UsageChartEmptyText is null) return;
        UsageChartCanvas.Children.Clear();
        var rows = _filteredHourlyUsageReportRows;
        // Keep the original hourly rows intact for CSV and Excel exports.
        if (rows.Count > 72)
        {
            bool monthly = (rows[^1].HourLocal - rows[0].HourLocal).TotalDays > 115;
            rows = rows.GroupBy(r => monthly ? new DateTime(r.HourLocal.Year,r.HourLocal.Month,1) : r.HourLocal.Date)
                .Select(g=>new HourlyUsageReportRow {
                    HourLocal=g.Key, HourLabel=g.Key.ToString(monthly ? "yyyy-MM" : "MM-dd"),
                    DownloadBytes=g.Sum(x=>x.DownloadBytes), UploadBytes=g.Sum(x=>x.UploadBytes)
                }).ToList();
        }
        var width = UsageChartCanvas.ActualWidth;
        var height = UsageChartCanvas.ActualHeight;
        if (width < 100 || height < 80) return;
        var maxTotal = rows.Count == 0 ? 0 : rows.Max(r => r.TotalBytes);
        if (maxTotal <= 0)
        {
            UsageChartEmptyText.Visibility = Visibility.Visible;
            return;
        }
        UsageChartEmptyText.Visibility = Visibility.Collapsed;
        const double left = 46, right = 10, top = 12, bottom = 32;
        var plotWidth = Math.Max(20, width - left - right);
        var plotHeight = Math.Max(20, height - top - bottom);

        for (var i = 0; i <= 4; i++)
        {
            var y = top + plotHeight * i / 4d;
            var line = new System.Windows.Shapes.Line
            {
                X1 = left, X2 = width - right, Y1 = y, Y2 = y,
                Stroke = ThemeService.Brush("EdgeBrush"), StrokeThickness = 1
            };
            UsageChartCanvas.Children.Add(line);
            var amount = maxTotal * (4 - i) / 4d;
            var label = new TextBlock { Text = FormatUsage((long)amount), FontSize = 9, Foreground = ThemeService.Brush("MutedBrush") };
            Canvas.SetLeft(label, 0); Canvas.SetTop(label, Math.Max(0, y - 7)); UsageChartCanvas.Children.Add(label);
        }

        var count = Math.Max(1, rows.Count);
        var step = plotWidth / count;
        var barWidth = Math.Max(2, Math.Min(18, step * 0.62));
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            var x = left + i * step + (step - barWidth) / 2;
            var downloadH = plotHeight * row.DownloadBytes / maxTotal;
            var uploadH = plotHeight * row.UploadBytes / maxTotal;
            if (downloadH > 0)
            {
                var downBar = new System.Windows.Shapes.Rectangle { RadiusX = 4, RadiusY = 4, Width = barWidth, Height = downloadH, Fill = ThemeService.Brush("DownloadBrush"), ToolTip = UiLanguage.Display($"{row.HourLabel} download: {FormatUsage(row.DownloadBytes)}") };
                Canvas.SetLeft(downBar, x); Canvas.SetTop(downBar, top + plotHeight - downloadH); UsageChartCanvas.Children.Add(downBar);
            }
            if (uploadH > 0)
            {
                var upBar = new System.Windows.Shapes.Rectangle { RadiusX = 4, RadiusY = 4, Width = barWidth, Height = uploadH, Fill = ThemeService.Brush("UploadBrush"), ToolTip = UiLanguage.Display($"{row.HourLabel} upload: {FormatUsage(row.UploadBytes)}") };
                Canvas.SetLeft(upBar, x); Canvas.SetTop(upBar, top + plotHeight - downloadH - uploadH); UsageChartCanvas.Children.Add(upBar);
            }
            if (i % Math.Max(1,(int)Math.Ceiling(72/step)) == 0 && x+50 < width)
            {
                var label = new TextBlock { Text = row.HourLabel, FontSize = 9, Foreground = ThemeService.Brush("MutedBrush") };
                Canvas.SetLeft(label, Math.Max(left, x - 4)); Canvas.SetTop(label, top + plotHeight + 5); UsageChartCanvas.Children.Add(label);
            }
        }

        var legendDownload = new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = ThemeService.Brush("DownloadBrush") };
        Canvas.SetLeft(legendDownload, Math.Max(left, width - 145)); Canvas.SetTop(legendDownload, 0); UsageChartCanvas.Children.Add(legendDownload);
        var downText = new TextBlock { Text = T("Download","تنزيل"), FontSize = 10, Foreground = ThemeService.Brush("BodyBrush") };
        Canvas.SetLeft(downText, Math.Max(left + 12, width - 132)); Canvas.SetTop(downText, -2); UsageChartCanvas.Children.Add(downText);
        var legendUpload = new System.Windows.Shapes.Rectangle { Width = 9, Height = 9, Fill = ThemeService.Brush("UploadBrush") };
        Canvas.SetLeft(legendUpload, Math.Max(left + 80, width - 65)); Canvas.SetTop(legendUpload, 0); UsageChartCanvas.Children.Add(legendUpload);
        var upText = new TextBlock { Text = T("Upload","رفع"), FontSize = 10, Foreground = ThemeService.Brush("BodyBrush") };
        Canvas.SetLeft(upText, Math.Max(left + 92, width - 52)); Canvas.SetTop(upText, -2); UsageChartCanvas.Children.Add(upText);
    }

    private async void ExportReportsCsv_Click(object sender, RoutedEventArgs e)
    {
        if (!_databaseReady) return;
        if (ReportFromDatePicker.SelectedDate > ReportToDatePicker.SelectedDate)
        {
            ApplyReportFilters();
            ReportFilterPanel.Visibility=Visibility.Visible;
            ReportFromDatePicker.Focus();
            return;
        }
        var choice = (ReportExportTypeCombo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Connection sessions";
        var dialog = new SaveFileDialog
        {
            Title = UiLanguage.Display("Export RoutePilot report"),
            Filter = "CSV (*.csv)|*.csv|Excel (*.xlsx)|*.xlsx",
            AddExtension = true,
            DefaultExt = ".csv",
            FileName = "RoutePilot-" + MakeSafeFileName(choice) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm")
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            var lines = new List<string[]>();
            static string[] Fields(params string[] values) => values;
            switch (choice)
            {
                case "Event log":
                    lines.Add(Fields("Time", "Device", "MAC", "Event", "Details"));
                    lines.AddRange(_filteredEventReportRows.Select(r => Fields(r.Timestamp, r.DeviceName, r.MacAddress, r.EventType, r.Details)));
                    break;
                case "Site visits (DNS)":
                    lines.Add(Fields("Time", "Device", "MAC", "IP", "Domain", "Detection method", "Status"));
                    lines.AddRange(_filteredSiteVisitReportRows.Select(r => Fields(r.Timestamp, r.DeviceName, r.MacAddress, r.IpAddress, r.Domain, r.DetectionMethod, r.Outcome)));
                    break;
                case "Quota alerts":
                    lines.Add(Fields("Time", "Device", "MAC", "Cycle", "Level", "Used", "Limit", "Message"));
                    lines.AddRange(_filteredQuotaAlertReportRows.Select(r => Fields(r.Timestamp, r.DeviceName, r.MacAddress, r.Period, r.Level, r.Used, r.Limit, r.Message)));
                    break;
                case "Usage by device":
                    lines.Add(Fields("Device", "MAC", "Download", "Upload", "Total", "Total bytes"));
                    lines.AddRange(_filteredUsageByDeviceReportRows.Select(r => Fields(r.DeviceName, r.MacAddress, r.Download, r.Upload, r.Total, r.TotalBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                    break;
                case "Hourly usage":
                    lines.Add(Fields("Hour", "Download bytes", "Upload bytes", "Total bytes"));
                    lines.AddRange(_filteredHourlyUsageReportRows.Select(r => Fields(r.HourLocal.ToString("yyyy-MM-dd HH:mm"), r.DownloadBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), r.UploadBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), r.TotalBytes.ToString(System.Globalization.CultureInfo.InvariantCulture))));
                    break;
                case "Most visited domains":
                    lines.Add(Fields("Domain", "Request count", "Distinct devices", "Last seen"));
                    lines.AddRange(_visibleDomainRanks.Select(r => Fields(r.Domain, r.QueryCount.ToString(System.Globalization.CultureInfo.InvariantCulture), r.DeviceCount.ToString(System.Globalization.CultureInfo.InvariantCulture), r.LastSeen)));
                    break;
                default:
                    lines.Add(Fields("Device", "IP address", "MAC", "Started", "Ended", "Duration", "Download", "Upload", "Total", "Result"));
                    lines.AddRange(_filteredSessionReportRows.Select(r => Fields(r.DeviceName, r.IpAddress, r.MacAddress, r.Started, r.Ended, r.Duration, r.Download, r.Upload, r.Total, r.Result)));
                    break;
            }
            var rtl = UiLanguage.Current.Arabic;
            var excel = dialog.FilterIndex==2 || dialog.FileName.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase);
            var destination=dialog.FileName;
            lines[0]=lines[0].Select(field=>UiLanguage.Display(field)).ToArray();
            await Task.Run(() =>
            {
                var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
                try
                {
                    if (excel) ReportWorkbook.Write(temp,lines,rtl);
                    else File.WriteAllLines(temp,lines.Select(fields=>string.Join(",",fields.Select(CsvEscape))),new UTF8Encoding(true));
                    File.Move(temp,destination,true);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            });
            ThemedMessageDialog.Show($"Report exported successfully.\n\n{dialog.FileName}", "Export complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ThemedMessageDialog.Show("Could not export the report.\n\n" + ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    internal static string CsvEscape(string? value)
    {
        value ??= "";
        var first = value.AsSpan();
        while (!first.IsEmpty && (char.IsWhiteSpace(first[0]) || first[0]=='\uFEFF')) first=first[1..];
        if (!first.IsEmpty && first[0] is '=' or '+' or '-' or '@') value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
    private static string MakeSafeFileName(string value) => string.Concat(value.Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '-')).Trim('-');
}
