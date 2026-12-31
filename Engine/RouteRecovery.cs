namespace HotspotManager.Engine;

internal static class RouteRecovery
{
    // A failed stop must not erase the saved route or start another share.
    internal static async Task<bool> StopForResetAsync(Func<bool> wired,Func<bool> wifi,
        Func<Task> stopWired,Func<Task> stopWifi,Func<bool> exiting)
    {
        if(exiting())return false;
        bool stopReviewedWifi=wifi();
        if(wired())await stopWired();
        if(exiting()||wired())return false;
        if(wifi())
        {
            if(!stopReviewedWifi)return false;
            await stopWifi();
        }
        return !exiting()&&!wired()&&!wifi();
    }

    // Windows can publish the adapter before its connection profile or capture
    // binding is ready. Keep the saved intent across transient startup failures.
    internal static async Task Run(Func<bool> pending, Func<bool> ready, Func<Task<bool>> start,
        Action<Exception> report, Func<int,Task> delay)
    {
        int failures=0;
        while(pending())
        {
            try
            {
                if(ready() && pending() && await start()) return;
            }
            catch(Exception error) { report(error); }
            if(!pending()) return;
            await delay(failures++ switch { <4=>2000, <12=>5000, _=>15000 });
        }
    }
}
