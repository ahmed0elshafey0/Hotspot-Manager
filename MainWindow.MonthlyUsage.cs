using HotspotManager.Engine;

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

    private static long MonthlySum(DeviceCalendarUsage calendar) =>
        calendar.Monthly.Values.Aggregate(0L, (sum, value) => SaturatingAdd(sum, Math.Max(0, value)));
}
