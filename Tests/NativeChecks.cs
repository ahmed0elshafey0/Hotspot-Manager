using System.Net;
using HotspotManager.Engine;

internal static class NativeChecks
{
    public static async Task Run(string root)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var helper = new NativeClassifier((_, mac, _, _) => done.TrySetResult(mac), Path.Combine(root, "Classifier"));
        helper.Submit("example.org", "unrelated", IPAddress.Loopback, IPAddress.Parse("192.0.2.1"));
        helper.Submit("www.tiktok.com", "expected", IPAddress.Loopback, IPAddress.Parse("192.0.2.2"));
        if (await done.Task.WaitAsync(TimeSpan.FromSeconds(10)) != "expected")
            throw new InvalidDataException("Wrong nDPI match");
        Console.WriteLine("Windows nDPI integration passed: " + helper.Status);
    }
}
