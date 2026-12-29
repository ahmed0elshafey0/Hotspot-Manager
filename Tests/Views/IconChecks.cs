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
        if(!SiteIcons.AllowedHop(new Uri("https://www.example.org/favicon.ico"),"example.org") ||
           new[]{"http://example.org","https://127.0.0.1","https://example.org.example.net","https://www.example.org:8080","https://user@example.org"}
           .Any(url=>SiteIcons.AllowedHop(new Uri(url),"example.org")))throw new Exception("Unsafe icon redirect");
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
            var distinct=new HashSet<string>();
            foreach(var host in new[]{"facebook.com","instagram.com","linkedin.com","tiktok.com","x.com"})
            {
                var local=await cache.Get(host)??throw new Exception("Missing bundled icon "+host);
                using var stream=new MemoryStream(local);
                var frame=new PngBitmapDecoder(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames[0];
                if(frame.PixelWidth!=32 || frame.PixelHeight!=32 || !distinct.Add(Convert.ToBase64String(local)) ||
                    !(await cache.Get("www."+host)).SequenceEqual(local))throw new Exception("Wrong local icon "+host);
            }
            if(await cache.Get("notfacebook.com")!=null || calls!=0)throw new Exception("Icon domain boundary");
            Console.WriteLine("Five offline site icons, www aliases, DIB decoding and redirect scope passed");
            if(await cache.Get("example.org")!=null||calls!=0)throw new Exception("Not opt-in");
            cache.Enable(true);
            var results=await Task.WhenAll(Enumerable.Range(0,32).Select(i=>cache.Get("Example.org")));
            if(calls!=1||results.Any(x=>x==null))throw new Exception("Icon coalescing");
            var offline=new SiteIcons(folder.FullName,(_,_)=>throw new IOException());
            if(await offline.Get("example.org")==null)throw new Exception("Missing offline icon");
            File.SetLastWriteTimeUtc(folder.GetFiles("*.png").Single().FullName,DateTime.UtcNow.AddDays(-21));
            offline.Enable(true);
            if(await offline.Get("example.org")==null)throw new Exception("Lost stale icon during outage");
            Console.WriteLine("Site icon validation, opt-in, 32 concurrent requests, restart and stale fallback passed");
        }
        finally {folder.Delete(true);}
    }
}
