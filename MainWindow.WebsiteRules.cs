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
        _engineSettings.WebsiteFiltersEnabled = WebsiteFiltersToggle.IsChecked == true;
        SaveEngineSettings();
        await RefreshWebsiteBlockRulesAsync();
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
            WebsiteBlockStatusText.Text = "The settings database is not available.";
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
            WebsiteBlockStatusText.Text = "Could not add the website rule: " + ex.Message;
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
        catch (Exception ex) { WebsiteBlockStatusText.Text = "Could not update the rule: " + ex.Message; }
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
        catch (Exception ex) { WebsiteBlockStatusText.Text = "Could not remove the rule: " + ex.Message; }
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

    private async Task RefreshWebsiteBlockRulesAsync()
    {
        if (!_databaseReady || _exitCleanupCompleted) return;
        _websiteRefresh?.Cancel();
        using var refresh = new CancellationTokenSource();
        _websiteRefresh = refresh;
        var token = refresh.Token;
        try
        {
            var enabled = _engineSettings.WebsiteFiltersEnabled;
            var rules = _database.GetWebsiteBlockRules();
            var addresses = rules.ToDictionary(r => r.Id, r => ParseCached(r.ResolvedIpv4Addresses));
            var partial = new HashSet<long>();
            void Publish(bool pending)
            {
                token.ThrowIfCancellationRequested();
                var targets = rules.Where(r => enabled && r.IsEnabled).SelectMany(r => addresses[r.Id]).Distinct().ToArray();
                var active = _trafficMonitor?.IsRunning == true;
                string? error = null;
                if (active)
                {
                    try { _trafficMonitor!.SetBlockedWebsiteAddresses(targets); }
                    catch (Exception ex) { error = ex.Message; }
                }
                WebsiteBlockRulesGrid.ItemsSource = rules.Select(r => new WebsiteBlockRuleDisplayRow
                {
                    Id = r.Id, Domain = r.Domain, IsEnabled = r.IsEnabled,
                    ResolvedAddresses = addresses[r.Id].Count == 0 ? "—" : string.Join(", ", addresses[r.Id].Select(ip => ip.ToString()).Order()),
                    Status = !r.IsEnabled ? "Disabled" : !enabled ? "Paused" : pending ? "Resolving…" :
                        addresses[r.Id].Count == 0 ? "Unresolved" : !active ? "Saved · monitor off" :
                        error != null ? "Check filter status" : partial.Contains(r.Id) ? "Partial DNS / cached" : "Filters installed"
                }).ToList();
                WebsiteBlockStatusText.Text = error ?? $"{rules.Count} rules · {targets.Length} addresses · " +
                    (!enabled ? "Website filters paused" : pending ? "Refreshing DNS…" : active ? "Monitoring active" : "Waiting for traffic monitor");
            }

            // Remove disabled rules immediately, before asynchronous DNS completes.
            Publish(enabled);
            if (!enabled) return;
            using var slots = new SemaphoreSlim(6);
            async Task<IPAddress[]?> Resolve(string host)
            {
                await slots.WaitAsync(token);
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(4));
                    return await Dns.GetHostAddressesAsync(host, timeout.Token);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
                catch (SocketException ex) when (ex.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData) { return []; }
                catch (SocketException) { return null; }
                finally { slots.Release(); }
            }
            await Task.WhenAll(rules.Where(r => r.IsEnabled).Select(async rule =>
            {
                var results = await Task.WhenAll(NetworkPolicy.Hosts(rule.Domain).Select(Resolve));
                token.ThrowIfCancellationRequested();
                var fresh = results.SelectMany(x => x ?? Array.Empty<IPAddress>()).Where(NetworkPolicy.Usable).ToHashSet();
                if (results.Any(x => x == null))
                {
                    partial.Add(rule.Id);
                    fresh.UnionWith(addresses[rule.Id]);
                }
                if (!fresh.SetEquals(addresses[rule.Id]))
                    _database.UpdateWebsiteBlockRuleResolvedAddresses(rule.Id, fresh.Select(ip => ip.ToString()));
                addresses[rule.Id] = fresh;
            }));
            Publish(false);
            _lastWebsiteBlockRefreshUtc = DateTime.UtcNow;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested) WebsiteBlockStatusText.Text = "Could not refresh rules: " + ex.Message;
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
