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

    private async Task RefreshWebsiteBlockRulesAsync(bool applyToMonitor = true)
    {
        if (!_databaseReady || _websiteBlockRefreshInProgress) return;
        _websiteBlockRefreshInProgress = true;
        try
        {
            var rules = _database.GetWebsiteBlockRules();
            string? filterApplyError = null;
            var rows = new List<WebsiteBlockRuleDisplayRow>();
            var allBlockedAddresses = new HashSet<IPAddress>();

            foreach (var rule in rules)
            {
                var resolved = ParseCachedIpv4(rule.ResolvedIpv4Addresses);
                string status;
                if (rule.IsEnabled)
                {
                    try
                    {
                        var namesToResolve = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { rule.Domain };
                        if (!rule.Domain.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) namesToResolve.Add("www." + rule.Domain);
                        var fresh = new HashSet<IPAddress>();
                        foreach (var name in namesToResolve)
                        {
                            try
                            {
                                var addresses = await Dns.GetHostAddressesAsync(name);
                                foreach (var address in addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork)) fresh.Add(address);
                            }
                            catch { /* retain cached addresses for this hostname when DNS temporarily fails */ }
                        }
                        if (fresh.Count > 0)
                        {
                            resolved = fresh;
                            _database.UpdateWebsiteBlockRuleResolvedAddresses(rule.Id, resolved.Select(a => a.ToString()));
                        }
                        status = resolved.Count > 0 ? $"Enabled · {resolved.Count} IPv4 address(es)" : "Enabled · waiting for DNS";
                    }
                    catch
                    {
                        status = resolved.Count > 0 ? $"Enabled · cached {resolved.Count} IPv4" : "Enabled · unresolved";
                    }
                    foreach (var address in resolved) allBlockedAddresses.Add(address);
                }
                else status = "Disabled";

                rows.Add(new WebsiteBlockRuleDisplayRow
                {
                    Id = rule.Id,
                    Domain = rule.Domain,
                    IsEnabled = rule.IsEnabled,
                    ResolvedAddresses = resolved.Count == 0 ? "—" : string.Join(", ", resolved.Select(a => a.ToString()).OrderBy(a => a, StringComparer.Ordinal)),
                    Status = status
                });
            }

            _resolvedBlockedWebsiteAddresses = allBlockedAddresses.ToArray();
            WebsiteBlockRulesGrid.ItemsSource = rows;
            if (applyToMonitor && _trafficMonitor != null)
            {
                try { _trafficMonitor.SetBlockedWebsiteAddresses(_resolvedBlockedWebsiteAddresses); }
                catch (Exception ex) { filterApplyError = ex.Message; }
            }

            _lastWebsiteBlockRefreshUtc = DateTime.UtcNow;
            var state = _trafficMonitor?.IsRunning == true ? "Traffic engine is running." : "Start the hotspot and traffic engine to enforce rules.";
            WebsiteBlockStatusText.Text = rules.Count == 0
                ? "No website rules yet. Add a domain above."
                : $"{rules.Count} rule(s) saved · {allBlockedAddresses.Count} IPv4 address(es) resolved · {state} IP-based filtering is best-effort.{(filterApplyError is null ? string.Empty : " Filter update error: " + filterApplyError)}";
        }
        catch (Exception ex)
        {
            WebsiteBlockStatusText.Text = "Could not refresh website rules: " + ex.Message;
        }
        finally { _websiteBlockRefreshInProgress = false; }
    }

    private static HashSet<IPAddress> ParseCachedIpv4(string? value)
    {
        var result = new HashSet<IPAddress>();
        if (string.IsNullOrWhiteSpace(value)) return result;
        foreach (var part in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (IPAddress.TryParse(part, out var address) && address.AddressFamily == AddressFamily.InterNetwork) result.Add(address);
        return result;
    }
}
