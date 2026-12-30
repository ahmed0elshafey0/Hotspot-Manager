namespace HotspotManager.Engine;

internal static class QuotaWarnings
{
    // The monitor owns the 100% event. The periodic check can run before or
    // after that event and must never report an exhausted allowance as 90%.
    internal static int Take(long used, long limit, List<int> shown)
    {
        if (limit <= 0 || used <= 0 || used >= limit) return 0;
        var percent = (int)(used * 100m / limit);
        var level = percent >= 90 ? 90 : percent >= 80 ? 80 : 0;
        if (level == 0 || shown.Contains(level) || shown.Contains(90)) return 0;
        if (!shown.Contains(80)) shown.Add(80);
        if (level == 90) shown.Add(90);
        return level;
    }
}
