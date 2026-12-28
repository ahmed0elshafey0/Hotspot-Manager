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
    private async void WebsiteFiltersToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender == AdultSitesToggle && AdultSitesToggle.IsChecked == true)
            WebsiteFiltersToggle.IsChecked = true;
        _engineSettings.WebsiteFiltersEnabled = WebsiteFiltersToggle.IsChecked == true;
        if (sender == LocalDnsToggle && LocalDnsToggle.IsChecked != true)
            AdultSitesToggle.IsChecked = QuicToggle.IsChecked = SecureDnsToggle.IsChecked = false;
        if (AdultSitesToggle.IsChecked == true || QuicToggle.IsChecked == true || SecureDnsToggle.IsChecked == true)
            LocalDnsToggle.IsChecked = true;
        _engineSettings.ReduceQuicDiscovery = QuicToggle.IsChecked == true;
        _engineSettings.LimitEncryptedDns = SecureDnsToggle.IsChecked == true;
        _engineSettings.BlockAdultSites = AdultSitesToggle.IsChecked == true;
        _engineSettings.LocalDnsEnabled = LocalDnsToggle.IsChecked == true;
        _engineSettings.UseNdpi = NdpiToggle.IsChecked == true;
        SaveEngineSettings();
        await RefreshWebsiteBlockRulesAsync();
    }

    private void ClearWebsiteSearch_Click(object sender, RoutedEventArgs e)
    {
        WebsiteSearchBox.Clear();
        WebsiteSearchBox.Focus();
    }

    private void WebsiteSearch_Changed(object sender, TextChangedEventArgs e) => FilterWebsiteRows();

    private void FilterWebsiteRows()
    {
        if (WebsiteBlockRulesGrid?.ItemsSource is not List<WebsiteBlockRuleDisplayRow> rows) return;
        var term = WebsiteSearchBox.Text.Trim();
        var view = WebsiteBlockRulesGrid.Items;
        view.Filter = term.Length == 0 ? null : item => item is WebsiteBlockRuleDisplayRow row &&
            row.Domain.Contains(term, StringComparison.OrdinalIgnoreCase);
        WebsiteMatchCount.Text = $"{view.Count} / {rows.Count}";
    }

    private void WebsiteDomain_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || e.IsRepeat) return;
        e.Handled = true;
        AddWebsiteBlockRule_Click(sender, e);
    }

    private async void AddWebsiteBlockRule_Click(object sender, RoutedEventArgs e)
    {
        if (!_databaseReady)
        {
            WebsiteBlockStatusText.Message = "The settings database is not available.";
            return;
        }
        try
        {
            var domain = NormalizeWebsiteDomain(WebsiteDomainBox.Text);
            _database.AddWebsiteBlockRule(domain);
            WebsiteDomainBox.Clear();
            _database.RecordEvent(null, "WEBSITE_BLOCK_ADDED", $"Website block rule added for {domain}.");
            await RefreshWebsiteBlockRulesAsync();
        }
        catch (Exception ex)
        {
            WebsiteBlockStatusText.Message = "Could not add the website rule: " + ex.Message;
        }
    }

    private async void RefreshWebsiteBlockRules_Click(object sender, RoutedEventArgs e) => await RefreshWebsiteBlockRulesAsync();

    private async void WebsiteBlockToggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WebsiteBlockRuleDisplayRow row || !_databaseReady) return;
        try
        {
            _database.SetWebsiteBlockRuleEnabled(row.Id, !row.IsEnabled);
            _database.RecordEvent(null, row.IsEnabled ? "WEBSITE_BLOCK_DISABLED" : "WEBSITE_BLOCK_ENABLED", $"Website block rule {(row.IsEnabled ? "disabled" : "enabled")} for {row.Domain}.");
            await RefreshWebsiteBlockRulesAsync();
        }
        catch (Exception ex) { WebsiteBlockStatusText.Message = "Could not update the rule: " + ex.Message; }
    }

    private async void DeleteWebsiteBlockRule_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not WebsiteBlockRuleDisplayRow row || !_databaseReady) return;
        var answer = ThemedMessageDialog.Show($"Remove the website block rule for {row.Domain}?", "Remove website rule", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            _database.DeleteWebsiteBlockRule(row.Id);
            _database.RecordEvent(null, "WEBSITE_BLOCK_REMOVED", $"Website block rule removed for {row.Domain}.");
            await RefreshWebsiteBlockRulesAsync();
        }
        catch (Exception ex) { WebsiteBlockStatusText.Message = "Could not remove the rule: " + ex.Message; }
    }

    private static string NormalizeWebsiteDomain(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) throw new ArgumentException("Enter a website domain, for example example.com.");
        var value = input.Trim();
        if (!value.Contains("://", StringComparison.Ordinal)) value = "https://" + value;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Enter a domain such as example.com or a valid http/https URL.");
        var host = new System.Globalization.IdnMapping().GetAscii(uri.DnsSafeHost.TrimEnd('.')).ToLowerInvariant();
        if (IPAddress.TryParse(host, out _) || Uri.CheckHostName(host) != UriHostNameType.Dns || !host.Contains('.'))
            throw new ArgumentException("Enter a domain name, not an IP address or local hostname.");
        if (host.Length > 253 || host.Split('.').Any(label => label.Length is < 1 or > 63 || label.StartsWith('-') || label.EndsWith('-')))
            throw new ArgumentException("The domain name is not valid.");
        return host;
    }

    private readonly Dictionary<long, WebsiteAddressCache> _websiteCaches = new();
    private readonly SemaphoreSlim _websiteDnsSlots = new(8);
    private Action<string>? _observeWebsiteHost;
    private Action<string, IPAddress[]>? _acceptAppDns;

    private void UpdateAppStatus()
    {
        var status = string.Join("   •   ", new[] { _trafficMonitor?.AppStatus, _trafficMonitor?.AdvancedStatus }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        AppStatusText.Message = status;
        AppStatusText.Visibility = status.Length == 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }

    private void AttachAppDns(L2HotspotTrafficMonitor monitor)
    {
        monitor.AppResolved += (host, answers) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_exitCleanupCompleted || monitor != _trafficMonitor || !_engineSettings.WebsiteFiltersEnabled) return;
            try { _acceptAppDns?.Invoke(host, answers); }
            catch (Exception ex) { WebsiteBlockStatusText.Message = "Could not apply DNS response. " + ex.Message; }
        }));
    }

    private async Task<IPAddress[]?> ResolveWebsiteHostAsync(string host, CancellationToken token)
    {
        await _websiteDnsSlots.WaitAsync(token);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            return await Dns.GetHostAddressesAsync(host, timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData) { return []; }
        catch (SocketException) { return null; }
        finally { _websiteDnsSlots.Release(); }
    }

    private async Task RefreshWebsiteBlockRulesAsync()
    {
        if (!_databaseReady || _exitCleanupCompleted) return;
        _observeWebsiteHost = null;
        _acceptAppDns = null;
        _websiteRefresh?.Cancel();
        using var refresh = new CancellationTokenSource();
        _websiteRefresh = refresh;
        var token = refresh.Token;
        try
        {
            var enabled = _engineSettings.WebsiteFiltersEnabled;
            var scoped = RefreshPoliciesAsync(enabled, token);
            var inWindow = GlobalWindow(DateTime.Now);
            var rules = _database.GetWebsiteBlockRules();
            var now = DateTime.UtcNow;
            _trafficMonitor?.ConfigureFilters(_engineSettings, rules.Where(r => enabled && inWindow && r.IsEnabled)
                .Select(r => r.Domain).ToArray(), _icsSourceAdapterId ?? _selectedAdapter?.Id ??
                (AdapterSelector.SelectedItem as AdapterRow)?.Id);
            var activeIds = rules.Where(r => enabled && inWindow && r.IsEnabled).Select(r => r.Id).ToHashSet();
            foreach (var id in _websiteCaches.Keys.Where(id => !activeIds.Contains(id)).ToArray())
                _websiteCaches.Remove(id);
            var addresses = rules.ToDictionary(r => r.Id, r => ParseCached(r.ResolvedIpv4Addresses));
            foreach (var id in activeIds)
            {
                if (!_websiteCaches.TryGetValue(id, out var cache))
                    _websiteCaches[id] = cache = new WebsiteAddressCache(addresses[id], now);
                addresses[id] = cache.Current(now);
            }
            var partial = new HashSet<long>();
            void Publish(bool pending)
            {
                token.ThrowIfCancellationRequested();
                var targets = rules.Where(r => enabled && inWindow && r.IsEnabled).SelectMany(r => addresses[r.Id]).Distinct().ToArray();
                var active = _trafficMonitor?.IsRunning == true;
                string? error = null;
                if (active)
                {
                    try { _trafficMonitor!.SetBlockedWebsiteAddresses(targets); }
                    catch (Exception ex) { error = ex.Message; }
                }
                UpdateAppStatus();
                WebsiteBlockRulesGrid.ItemsSource = rules.Select(r => new WebsiteBlockRuleDisplayRow
                {
                    Id = r.Id, Domain = r.Domain, IsEnabled = r.IsEnabled,
                    ResolvedAddresses = addresses[r.Id].Count == 0 ? "—" : string.Join(", ", addresses[r.Id].Select(ip => ip.ToString()).Order()),
                    Status = !r.IsEnabled ? "Disabled" : !enabled || !inWindow ? "Paused" : pending ? "Resolving…" :
                        addresses[r.Id].Count == 0 ? "Unresolved" : !active ? "Saved · monitor off" :
                        error != null ? "Check filter status" : partial.Contains(r.Id) ? "Partial DNS / cached" : "IP rules loaded"
                }).ToList();
                FilterWebsiteRows();
                WebsiteBlockStatusText.Message = error ?? $"{rules.Count} rules · {targets.Length} addresses · " +
                    (!enabled ? "Website filters paused" : pending ? "Refreshing DNS…" : active ? "Monitoring active" : "Waiting for traffic monitor");
            }

            // Remove disabled rules immediately, before asynchronous DNS completes.
            Publish(enabled && inWindow);
            if (!enabled || !inWindow)
            {
                await scoped;
                if (!token.IsCancellationRequested) _lastWebsiteBlockRefreshUtc = DateTime.UtcNow;
                return;
            }
            // Resolve matching client queries independently through Windows. Never trust
            // a packet-supplied destination as a request to install a machine-wide block.
            bool refreshing = true;
            async Task LearnAsync(long id, string host, Action<string> owner)
            {
                try
                {
                    var found = await ResolveWebsiteHostAsync(host, CancellationToken.None);
                    if (_exitCleanupCompleted || _observeWebsiteHost != owner || found == null ||
                        !_websiteCaches.TryGetValue(id, out var cache)) return;
                    cache.Remember(found, DateTime.UtcNow);
                    var updated = cache.Current(DateTime.UtcNow);
                    if (updated.SetEquals(addresses[id])) return;
                    addresses[id] = updated;
                    Publish(refreshing);
                }
                catch (Exception ex)
                {
                    if (_observeWebsiteHost == owner && !_exitCleanupCompleted)
                        WebsiteBlockStatusText.Message = "Could not update app addresses. " + ex.Message;
                }
            }
            void Observe(string host)
            {
                foreach (var rule in rules.Where(r => r.IsEnabled))
                    if (_websiteCaches[rule.Id].Observe(rule.Domain, host, DateTime.UtcNow))
                        _ = LearnAsync(rule.Id, host, Observe);
            }
            _observeWebsiteHost = Observe;
            _acceptAppDns = (host, answers) =>
            {
                var changed = false;
                foreach (var rule in rules.Where(r => r.IsEnabled && NetworkPolicy.MatchesAppHost(r.Domain, host)))
                {
                    var cache = _websiteCaches[rule.Id];
                    cache.Remember(answers, DateTime.UtcNow);
                    var current = cache.Current(DateTime.UtcNow);
                    if (current.SetEquals(addresses[rule.Id])) continue;
                    addresses[rule.Id] = current;
                    changed = true;
                }
                if (changed) Publish(refreshing);
            };
            await Task.WhenAll(rules.Where(r => r.IsEnabled).Select(async rule =>
            {
                var results = await Task.WhenAll(NetworkPolicy.Hosts(rule.Domain)
                    .Select(host => ResolveWebsiteHostAsync(host, token)));
                token.ThrowIfCancellationRequested();
                var fresh = results.SelectMany(x => x ?? Array.Empty<IPAddress>()).Where(NetworkPolicy.Usable).ToHashSet();
                if (results.Any(x => x == null) || fresh.Count == 0) partial.Add(rule.Id);
                var cache = _websiteCaches[rule.Id];
                cache.Remember(fresh, DateTime.UtcNow);
                addresses[rule.Id] = cache.Current(DateTime.UtcNow);
                // Only persist current resolver results. Short-lived learned addresses stay in memory.
                if (!fresh.SetEquals(ParseCached(rule.ResolvedIpv4Addresses)))
                    _database.UpdateWebsiteBlockRuleResolvedAddresses(rule.Id, fresh.Select(ip => ip.ToString()));
                Publish(true);
            }));
            await scoped;
            refreshing = false;
            Publish(false);
            _lastWebsiteBlockRefreshUtc = DateTime.UtcNow;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) WebsiteBlockStatusText.Message = "Could not refresh rules: " + ex.Message;
        }
        finally { if (ReferenceEquals(refresh, _websiteRefresh)) _websiteRefresh = null; }
    }

    private static HashSet<IPAddress> ParseCached(string? value)
    {
        var result = new HashSet<IPAddress>();
        foreach (var part in (value ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (IPAddress.TryParse(part, out var ip) && NetworkPolicy.Usable(ip)) result.Add(ip);
        return result;
    }
}
