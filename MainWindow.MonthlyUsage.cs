using HotspotManager.Engine;
using HotspotManager.Services;
using System.Windows;

namespace HotspotManager;

public partial class MainWindow
{
    // Reports overlap the saved counters. Never sum two copies of the same traffic.
    private void ReconcileMonthlyUsage(bool explicitRecovery = false)
    {
        var state = _quotaState;
        var monthly = state.Calendar.Monthly;
        var start = DeviceCalendarUsage.MonthStart(state.Calendar.Day);
        var month = GetQuotaPeriodKey("Monthly", start);
        var incomplete = state.MonthlyUsedBytes <= 0 || !monthly.Values.Any(bytes => bytes > 0);
        if (explicitRecovery || (incomplete && !state.ManualResetMonths.Contains(month)
            && !_database.HasMonthlyReset(start)))
        {
            foreach (var (mac, bytes) in _database.GetDeviceTotalsSince(start, start.AddMonths(1)))
            {
                if (bytes > monthly.GetValueOrDefault(mac)) monthly[mac] = bytes;
            }
        }

        // A device can be offline for the whole run. Refresh quota policy before
        // the first snapshot, independently of capture, and only for this cycle.
        foreach (var mac in state.DeviceQuotaPeriods.Keys)
        {
            if (GetDeviceQuotaPeriod(mac) != "Monthly" ||
                state.DeviceQuotaPeriodKeys.GetValueOrDefault(mac) != month) continue;
            var counter = state.DeviceQuotaPeriodUsedBytes.GetValueOrDefault(mac);
            var used = Math.Max(counter, monthly.GetValueOrDefault(mac));
            if (used > 0) monthly[mac] = used;
            if (used == counter) continue;
            state.DeviceQuotaPeriodUsedBytes[mac] = used;
            _trafficEngine.SetDeviceQuotaUsedBytes(mac, used);
        }
        state.MonthlyUsedBytes = Math.Max(state.MonthlyUsedBytes, MonthlySum(state.Calendar));
    }

    // Historical limits can cut off a device. Only restore after an explicit preview,
    // never on startup, and never overwrite an existing quota or imported policy.
    private bool Missing(string mac, decimal value, string unit) =>
            !_quotaState.DeviceQuotas.ContainsKey(mac) && !_quotaState.DeviceQuotaPeriods.ContainsKey(mac) &&
            _trafficEngine.GetDevice(mac) is { } device &&
            (!device.QuotaEnabled || device.QuotaBytes == (long)QuotaToBytes(value, unit));

    private KeyValuePair<string,(decimal Value,string Unit)>[] MissingLimits() =>
        _database.RecordedMonthlyLimits().Where(pair => Missing(pair.Key, pair.Value.Value, pair.Value.Unit))
            .OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray();

    private void OfferMissingLimits()
    {
        var limits = MissingLimits();
        if (limits.Length == 0) return;
        var preview = string.Join("\n", limits.Select(pair =>
            $"{pair.Key}  ·  {pair.Value.Value:0.###} {pair.Value.Unit}"));
        var prompt = T("Restore these missing monthly limits from history? Devices over quota may lose access.",
            "استعادة حدود الشهر المفقودة من السجل؟ قد ينقطع الإنترنت عن الأجهزة التي تجاوزت حصتها.");
        if (ThemedMessageDialog.Show(prompt + "\n\n" + preview, T("Monthly limits","حدود الشهر"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        RestoreMissingLimits(limits);
    }

    private void RestoreMissingLimits(KeyValuePair<string,(decimal Value,string Unit)>[] limits)
    {
        foreach (var (mac, limit) in limits)
        {
            if (!Missing(mac, limit.Value, limit.Unit)) continue;
            var used = _quotaState.Calendar.Monthly.GetValueOrDefault(mac);
            _quotaState.DeviceQuotas[mac] = limit.Value;
            _quotaState.DeviceQuotaUnits[mac] = limit.Unit;
            _quotaState.DeviceQuotaPeriods[mac] = "Monthly";
            _quotaState.DeviceQuotaPeriodKeys[mac] = _quotaState.UsageMonthKey;
            _quotaState.DeviceQuotaPeriodUsedBytes[mac] = used;
            _quotaState.DeviceQuotaWarningsShown.Remove(mac);
            _trafficEngine.SetDeviceQuotaUsedBytes(mac, used);
            _trafficEngine.SetDeviceQuota(mac, (long)QuotaToBytes(limit.Value, limit.Unit), true);
        }
    }

    private static long MonthlySum(DeviceCalendarUsage calendar) =>
        calendar.Monthly.Values.Aggregate(0L, (sum, value) => SaturatingAdd(sum, Math.Max(0, value)));
}
