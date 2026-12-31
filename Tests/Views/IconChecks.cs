using System.IO;
using System.Net;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HotspotManager.Services;

internal static class IconChecks
{
    internal static async Task Run()
    {
        foreach(var host in new[]{"localhost","10.0.0.1","127.1","[::1]","a.local","a/b.test","a@test.org","foo..test","local.home.arpa"})
            if(SiteIcons.Normalize(host)!=null)throw new Exception("Unexpected icon origin");
        foreach(var ip in new[]{"0.0.0.0","127.0.0.1","169.254.169.254","192.168.0.1","172.31.3.1","100.64.2.2","::1","::ffff:127.0.0.1","224.1.1.1","168.63.129.16"})
            if(SiteIcons.Public(IPAddress.Parse(ip)))throw new Exception("Unexpected icon address");
        if(!SiteIcons.Public(IPAddress.Parse("8.8.8.8")))throw new Exception("Public IPv4");
        foreach (var domain in new[]{"facebook.com","www.instagram.com","linkedin.com","tiktok.com","x.com","dns.google","chatgpt.com","ab.chatgpt.com",
            "ssl.gstatic.com","remotedesktop-pa.googleapis.com","wpad.mshome.net","mobile.events.data.microsoft.com",
            "v10.events.data.microsoft.com","ecs.office.com","teams.microsoft.com","apple.com","github.com","reddit.com"})
        {
            var offlineIcon = await SiteIcons.Shared.Get(domain);
            if (offlineIcon == null || SiteIcons.Sanitize(offlineIcon).Length == 0) throw new Exception("Missing offline icon: " + domain);
        }
        if(await SiteIcons.Shared.Get("fakechatgpt.com")!=null || await SiteIcons.Shared.Get("google.com.unrelated.invalid")!=null)
            throw new Exception("Unrelated domain inherited a brand");
        var dib = new byte[70];
        dib[2]=dib[4]=dib[6]=dib[7]=dib[10]=1;
        dib[12]=32; dib[14]=48; dib[18]=22; dib[22]=40; dib[26]=1; dib[30]=2;
        dib[34]=1; dib[36]=32; dib[65]=255;
        if (SiteIcons.Sanitize(dib)[0]!=137) throw new Exception("32-bit ICO conversion");
        using var bytes=new MemoryStream();
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(BitmapSource.Create(32,32,96,96,PixelFormats.Bgra32,null,new byte[4096],128)));
        png.Save(bytes);
        var image=bytes.ToArray();
        foreach(var bad in new[]{new byte[140000],new byte[128],image[..32]})
        {
            try { SiteIcons.Sanitize(bad);throw new Exception("Unexpected icon format"); }
            catch(InvalidDataException){ }
        }
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            int calls=0;
            var cache=new SiteIcons(folder.FullName,async (host,token)=>{
                Interlocked.Increment(ref calls);await Task.Delay(5,token);return image;
            });
            if(await cache.Get("example.org")!=null||calls!=0)throw new Exception("Not opt-in");
            cache.Enable(true);
            var results=await Task.WhenAll(Enumerable.Range(0,32).Select(i=>cache.Get("Example.org")));
            if(calls!=1||results.Any(x=>x==null))throw new Exception("Icon coalescing");
            var offline=new SiteIcons(folder.FullName,(_,_)=>throw new IOException());
            if(await offline.Get("example.org")==null)throw new Exception("Missing offline icon");
            File.SetLastWriteTimeUtc(folder.GetFiles("*.png").Single().FullName,DateTime.UtcNow.AddDays(-21));
            offline.Enable(true);
            if(await offline.Get("example.org")==null)throw new Exception("Lost stale icon during outage");
            await offline.StopAsync();
            await cache.StopAsync();
            int started=0;
            var busy=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var queue=new SiteIcons(folder.FullName,async (_,token)=>{
                if(Interlocked.Increment(ref started)==3)busy.SetResult();
                await Task.Delay(Timeout.Infinite,token);
                return image;
            });
            queue.Enable(true);
            var pending=Enumerable.Range(0,32).Select(i=>queue.Get($"queued{i}.example.org")).ToArray();
            await busy.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await queue.StopAsync().WaitAsync(TimeSpan.FromSeconds(3));
            if(started!=3 || pending.Any(t=>!t.IsCompletedSuccessfully||t.Result!=null))
                throw new Exception("Queued icon fetch survived revocation");
            for(int i=0;i<20;i++){queue.Enable(true);await queue.StopAsync();}
            Console.WriteLine("Icon cancellation drained three active and 29 queued requests");
            Console.WriteLine("Site icon validation, opt-in, 32 concurrent requests, restart and stale fallback passed");
        }
        finally {folder.Delete(true);}
    }
}
