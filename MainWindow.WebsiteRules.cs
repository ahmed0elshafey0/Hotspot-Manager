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

    private readonly Dictionary<string, WebsiteAddressCache> _websiteCaches = new();
    private readonly SemaphoreSlim _websiteDnsSlots = new(8);
    private Action<string>? _observeWebsiteHost;
    private Action<string, IPAddress[]>? _acceptAppDns;

    // Learned names keep arriving after the initial refresh task has completed.
    private CancellationTokenSource? _observerLifetime;
    private void StopWebsiteObservers()
    {
        _observeWebsiteHost = null;
        _acceptAppDns = null;
        var previous = _observerLifetime;
        _observerLifetime = null;
        previous?.Cancel();
        previous?.Dispose();
    }

    private void UpdateAppStatus()
    {
        var status = string.Join("   •   ", new[] { _trafficMonitor?.AppStatus, _trafficMonitor?.AdvancedStatus }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        AppStatusText.Message = status;
        AppStatusText.Visibility = status.Length == 0 ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }

    private readonly DispatcherBuffer<(L2HotspotTrafficMonitor Monitor, string Host, IPAddress[] Answers)> _answers;

    private void AttachAppDns(L2HotspotTrafficMonitor monitor) =>
        monitor.AppResolved += (host, answers) => _answers.Post((monitor, host, answers));

    private void ApplyAnswers(List<(L2HotspotTrafficMonitor Monitor, string Host, IPAddress[] Answers)> batch)
    {
        if (_exitCleanupCompleted || !_engineSettings.WebsiteFiltersEnabled) return;
        foreach (var (monitor, host, answers) in batch)
            if (monitor == _trafficMonitor) _acceptAppDns?.Invoke(host, answers);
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
        StopWebsiteObservers();
        _websiteRefresh?.Cancel();
        using var refresh = new CancellationTokenSource();
        _websiteRefresh = refresh;
        var token = refresh.Token;
        try
        {
            var enabled = _engineSettings.WebsiteFiltersEnabled;
            var rules = _database.GetWebsiteBlockRules();
            // Expand old whole-list windows once. Full blocks now always take precedence.
            var legacyWindows = _engineSettings.SiteRules.Where(r => r.Domain == "*").ToArray();
            foreach (var window in legacyWindows)
            {
                _engineSettings.SiteRules.Remove(window);
                foreach (var site in rules.Where(r => r.IsEnabled))
                    _engineSettings.SiteRules.Add(window with { Id = Guid.NewGuid(), Domain = site.Domain });
            }
            if (legacyWindows.Length > 0) SaveEngineSettings();
            var activeRules = _engineSettings.ActiveSiteRules(DateTime.Now);
            var scoped = RefreshPoliciesAsync(activeRules.Where(r => r.Clients.Length > 0).ToArray(), token);
            var domains = _engineSettings.GlobalDomains(rules.Where(r => r.IsEnabled).Select(r => r.Domain), activeRules);
            var now = DateTime.UtcNow;
            _trafficMonitor?.ConfigureFilters(_engineSettings, domains.ToArray(), _icsSourceAdapterId ?? _selectedAdapter?.Id ??
                (AdapterSelector.SelectedItem as AdapterRow)?.Id);
            foreach (var domain in _websiteCaches.Keys.Where(d => !domains.Contains(d)).ToArray())
                _websiteCaches.Remove(domain);
            var addresses = rules.ToDictionary(r => r.Domain, r => ParseCached(r.ResolvedIpv4Addresses), StringComparer.OrdinalIgnoreCase);
            foreach (var domain in domains)
            {
                if (!_websiteCaches.TryGetValue(domain, out var cache))
                    _websiteCaches[domain] = cache = new WebsiteAddressCache(addresses.GetValueOrDefault(domain) ?? [], now);
                addresses[domain] = cache.Current(now);
            }
            var partial = new HashSet<string>();
            void Publish(bool pending)
            {
                token.ThrowIfCancellationRequested();
                var targets = domains.SelectMany(domain => addresses[domain]).Distinct().ToArray();
                var active = _trafficMonitor?.IsRunning == true;
                string? error = null;
                if (active)
                {
                    try { _trafficMonitor!.SetBlockedWebsiteAddresses(targets); }
                    catch (Exception ex) { error = ex.Message; }
                }
                UpdateAppStatus();
                Controls.TableRows.Replace(WebsiteBlockRulesGrid, rules.Select(r => new WebsiteBlockRuleDisplayRow
                {
                    Id = r.Id, Domain = r.Domain, IsEnabled = r.IsEnabled,
                    Blocking = enabled && r.IsEnabled,
                    ResolvedAddresses = addresses[r.Domain].Count == 0 ? "—" : string.Join(", ", addresses[r.Domain].Select(ip => ip.ToString()).Order()),
                    Status = !r.IsEnabled ? "Disabled" : !enabled ? "Paused" : pending ? "Resolving…" :
                        addresses[r.Domain].Count == 0 ? "Unresolved" : !active ? "Saved · monitor off" :
                        error != null ? "Check filter status" : partial.Contains(r.Domain) ? "Partial DNS / cached" : "IP rules loaded"
                }).ToList());
                FilterWebsiteRows();
                WebsiteBlockStatusText.Message = error ?? $"{rules.Count} rules · {targets.Length} addresses · " +
                    (!enabled ? "Website filters paused" : pending ? "Refreshing DNS…" : active ? "Monitoring active" : "Waiting for traffic monitor");
            }

            // Remove disabled rules immediately, before asynchronous DNS completes.
            Publish(enabled);
            if (!enabled)
            {
                await scoped;
                if (!token.IsCancellationRequested) _lastWebsiteBlockRefreshUtc = DateTime.UtcNow;
                return;
            }
            // Resolve matching client queries independently through Windows. Never trust
            // a packet-supplied destination as a request to install a machine-wide block.
            _observerLifetime = new CancellationTokenSource();
            var observerToken = _observerLifetime.Token;
            bool refreshing = true;
            async Task LearnAsync(string domain, string host, Action<string> owner)
            {
                try
                {
                    var found = await ResolveWebsiteHostAsync(host, observerToken);
                    if (_exitCleanupCompleted || _observeWebsiteHost != owner || found == null ||
                        !_websiteCaches.TryGetValue(domain, out var cache)) return;
                    cache.Remember(found, DateTime.UtcNow);
                    var updated = cache.Current(DateTime.UtcNow);
                    if (updated.SetEquals(addresses[domain])) return;
                    addresses[domain] = updated;
                    Publish(refreshing);
                }
                catch (OperationCanceledException) when (observerToken.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    if (_observeWebsiteHost == owner && !_exitCleanupCompleted)
                        WebsiteBlockStatusText.Message = "Could not update app addresses. " + ex.Message;
                }
            }
            void Observe(string host)
            {
                foreach (var domain in domains)
                    if (_websiteCaches[domain].Observe(domain, host, DateTime.UtcNow))
                        _ = LearnAsync(domain, host, Observe);
            }
            _observeWebsiteHost = Observe;
            _acceptAppDns = (host, answers) =>
            {
                var changed = false;
                foreach (var domain in domains.Where(d => NetworkPolicy.MatchesSite(d, host)))
                {
                    var cache = _websiteCaches[domain];
                    cache.Remember(answers, DateTime.UtcNow);
                    var current = cache.Current(DateTime.UtcNow);
                    if (current.SetEquals(addresses[domain])) continue;
                    addresses[domain] = current;
                    changed = true;
                }
                if (changed) Publish(refreshing);
            };
            await Task.WhenAll(domains.Select(async domain =>
            {
                var results = await Task.WhenAll(NetworkPolicy.Hosts(domain)
                    .Select(host => ResolveWebsiteHostAsync(host, token)));
                token.ThrowIfCancellationRequested();
                var fresh = results.SelectMany(x => x ?? Array.Empty<IPAddress>()).Where(AppDnsTracker.PublicDestination).ToHashSet();
                if (results.Any(x => x == null) || fresh.Count == 0) partial.Add(domain);
                var cache = _websiteCaches[domain];
                cache.Remember(fresh, DateTime.UtcNow);
                addresses[domain] = cache.Current(DateTime.UtcNow);
                // Only persist current resolver results. Short-lived learned addresses stay in memory.
                var rule = rules.FirstOrDefault(r => r.Domain == domain);
                if (rule != null && !fresh.SetEquals(ParseCached(rule.ResolvedIpv4Addresses)))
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
            if (IPAddress.TryParse(part, out var ip) && AppDnsTracker.PublicDestination(ip)) result.Add(ip);
        return result;
    }
}
