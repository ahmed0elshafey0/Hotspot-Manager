using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;

namespace HotspotManager.Services;

// No third-party icon lookup. Only render normalized PNG pixels, never remote
// markup, script, SVG, an ICO container or arbitrary bytes from disk.
internal sealed class SiteIcons(string folder,Func<string,CancellationToken,Task<byte[]>>? fetch=null)
{
    internal static readonly SiteIcons Shared=new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HotspotManager","SiteIcons"));
    private const int MaxBytes=131072;
    private readonly object _gate=new();
    private readonly Dictionary<string,Task<byte[]?>> _active=[];
    private readonly Dictionary<string,(DateTime Until,byte[]? Data)> _memory=[];
    private readonly SemaphoreSlim _parallel=new(3);
    private CancellationTokenSource? _permit;
    private static readonly HttpClient Client=new(new SocketsHttpHandler
    {
        UseCookies=false,AllowAutoRedirect=false,UseProxy=false,MaxResponseHeadersLength=16,
        PooledConnectionLifetime=TimeSpan.FromMinutes(2),
        ConnectCallback=async (context,token)=>{
            var host=context.DnsEndPoint.Host;
            if(context.DnsEndPoint.Port!=443 || Normalize(host)!=host)throw new InvalidDataException();
            var ips=await Dns.GetHostAddressesAsync(host+".",AddressFamily.InterNetwork,token);
            if(ips.Length==0||ips.Any(ip=>!Public(ip)))throw new InvalidDataException();
            // Pin this connection to the checked address. TLS still validates the requested name.
            var socket=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            try { await socket.ConnectAsync(ips[0],443,token);return new NetworkStream(socket,true); }
            catch {socket.Dispose();throw;}
        }
    });

    internal void Enable(bool enabled)
    {
        CancellationTokenSource? old;
        lock(_gate)
        {
            if(enabled==(_permit!=null))return;
            old=_permit;
            _permit=enabled?new():null;
            _memory.Clear();
        }
        if(old!=null)
        {
            try { old.Cancel(); }
            finally { old.Dispose(); }
        }
    }

    internal Task StopAsync()
    {
        Enable(false);
        lock(_gate) return Task.WhenAll(_active.Values);
    }
    internal static bool Public(IPAddress ip)
    {
        if(ip.AddressFamily!=AddressFamily.InterNetwork)return false;
        var b=ip.GetAddressBytes();
        return b[0] is >0 and <224 and not 10 and not 127 &&
            !(b[0]==100 && b[1] is >=64 and <=127) &&
            !(b[0]==169 && b[1]==254) && !(b[0]==172 && b[1] is >=16 and <=31) &&
            !(b[0]==192 && (b[1] is 168 or 0 || b[1]==88 && b[2]==99)) &&
            !(b[0]==198 && (b[1] is 18 or 19 || b[1]==51 && b[2]==100)) &&
            !(b[0]==203 && b[1]==0 && b[2]==113) && !ip.Equals(IPAddress.Parse("168.63.129.16"));
    }
    internal static string? Normalize(string? value)
    {
        if(string.IsNullOrEmpty(value)||value.Length>253)return null;
        var domain=value.ToLowerInvariant();
        string[] labels=domain.Split('.');
        if(labels.Length<2 || labels[^1] is "local" or "localhost" or "internal" or "lan" or "home" or "arpa" or "onion" or "invalid" ||
            labels[^1].Length<2 || !char.IsAsciiLetter(labels[^1][0]) ||
            labels.Any(x=>x.Length is 0 or >63 || x[0]=='-'||x[^1]=='-'||x.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-')) ||
            IPAddress.TryParse(domain,out _))return null;
        return domain;
    }

    private static async Task<byte[]> Download(string domain,CancellationToken token)
    {
        using var response=await Client.GetAsync($"https://{domain}/favicon.ico",HttpCompletionOption.ResponseHeadersRead,token);
        if(response.StatusCode!=HttpStatusCode.OK || response.Content.Headers.ContentLength>MaxBytes ||
           response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() is not ("image/png" or "image/x-icon" or "image/vnd.microsoft.icon"))
            throw new InvalidDataException();
        await using var stream=await response.Content.ReadAsStreamAsync(token);
        using var output=new MemoryStream();
        var chunk=new byte[8192];
        int read;
        while((read=await stream.ReadAsync(chunk,token))>0)
        {
            if(output.Length+read>MaxBytes)throw new InvalidDataException();
            output.Write(chunk,0,read);
        }
        return output.ToArray();
    }

    // Decode only bounded, uncompressed 32-bit icon bitmaps. The doubled
    // DIB height includes the 1-bit transparency mask below the color rows.
    private static byte[]? BitmapIcon(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 40 || BinaryPrimitives.ReadUInt32LittleEndian(frame) != 40 ||
            BinaryPrimitives.ReadUInt16LittleEndian(frame[12..]) != 1 ||
            BinaryPrimitives.ReadUInt16LittleEndian(frame[14..]) != 32 ||
            BinaryPrimitives.ReadUInt32LittleEndian(frame[16..]) != 0 ||
            BinaryPrimitives.ReadUInt32LittleEndian(frame[32..]) != 0) return null;
        int width = BinaryPrimitives.ReadInt32LittleEndian(frame[4..]);
        int rows = BinaryPrimitives.ReadInt32LittleEndian(frame[8..]);
        if (width is < 1 or > 256 || rows is < 2 or > 512 || rows % 2 != 0) return null;
        int height = rows / 2, stride = width * 4, maskStride = ((width+31)/32)*4;
        int mask = 40 + height * stride;
        if (frame.Length < mask) return null;
        var pixels = new byte[stride * height];
        for (int y=0; y<height; y++)
            frame.Slice(40 + (height-1-y)*stride,stride).CopyTo(pixels.AsSpan(y*stride));
        if (!Enumerable.Range(0,width*height).Any(i => pixels[i*4+3] != 0))
        {
            if (frame.Length < mask + height*maskStride) return null;
            for (int y=0; y<height; y++)
                for (int x=0; x<width; x++)
                    if ((frame[mask+(height-1-y)*maskStride+x/8] & (128 >> (x%8))) == 0)
                        pixels[y*stride+x*4+3] = 255;
        }
        return Encode(BitmapSource.Create(width,height,96,96,System.Windows.Media.PixelFormats.Bgra32,null,pixels,stride));
    }

    internal static byte[] Sanitize(byte[] data)
    {
        if(data.Length is <33 or >MaxBytes)throw new InvalidDataException();
        ReadOnlySpan<byte> png=data;
        if(png[..4].SequenceEqual(new byte[]{0,0,1,0}))
        {
            var count=BinaryPrimitives.ReadUInt16LittleEndian(png[4..]);
            if(count is 0 or >64 || png.Length<6+16*count)throw new InvalidDataException();
            for(int i=0;i<count;i++)
            {
                var entry=png[(6+16*i)..];
                var offset=BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
                var size=BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
                if(offset<6+16*count||size<33||size>png.Length||offset>png.Length-size)continue;
                if (png[offset]!=137)
                {
                    if (BitmapIcon(png.Slice(offset,size)) is { } converted) return converted;
                    continue;
                }
                png=png.Slice(offset,size);break;
            }
        }
        if (!png[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) ||
            !png[12..16].SequenceEqual("IHDR"u8) || BinaryPrimitives.ReadUInt32BigEndian(png[8..])!=13 ||
            BinaryPrimitives.ReadUInt32BigEndian(png[16..]) is 0 or >256 ||
            BinaryPrimitives.ReadUInt32BigEndian(png[20..]) is 0 or >256)throw new InvalidDataException();
        using var clean=new MemoryStream();
        clean.Write(png[..33]);
        int pos=33;
        while(true)
        {
            if(pos>png.Length-12)throw new InvalidDataException();
            var size=BinaryPrimitives.ReadInt32BigEndian(png[pos..]);
            if(size<0 || size>png.Length-pos-12)throw new InvalidDataException();
            var type=png.Slice(pos+4,4);
            if(type.SequenceEqual("IHDR"u8))throw new InvalidDataException();
            if(type.SequenceEqual("PLTE"u8)||type.SequenceEqual("tRNS"u8)||type.SequenceEqual("IDAT"u8)||type.SequenceEqual("IEND"u8))
                clean.Write(png.Slice(pos,12+size));
            pos+=12+size;
            if(type.SequenceEqual("IEND"u8))break;
        }
        clean.Position=0;
        var image=new PngBitmapDecoder(clean,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
        return Encode(image);
    }

    private static byte[] Encode(BitmapSource image)
    {
        var encoder=new PngBitmapEncoder();
        double scale=Math.Min(1,32d/Math.Max(image.PixelWidth,image.PixelHeight));
        encoder.Frames.Add(BitmapFrame.Create(new TransformedBitmap(image,new System.Windows.Media.ScaleTransform(scale,scale))));
        using var output=new MemoryStream();
        encoder.Save(output);
        if(output.Length>MaxBytes)throw new InvalidDataException();
        return output.ToArray();
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string,byte[]> Brands=new();

    private static string? BundledName(string host)
    {
        bool Is(string root) => host == root || host.EndsWith("." + root, StringComparison.Ordinal);
        if (Is("chatgpt.com") || Is("openai.com") || Is("oaistatic.com") || Is("oaiusercontent.com")) return "openai";
        if (Is("mshome.net") || Is("windows.com") || Is("windows.net") || Is("windowsupdate.com") || Is("msftconnecttest.com") || Is("msftncsi.com")) return "windows";
        if (Is("teams.microsoft.com") || Is("teams.live.com")) return "microsoftteams";
        if (Is("outlook.com") || Is("outlook.live.com") || Is("outlook.office.com") || Is("outlook.office365.com")) return "microsoftoutlook";
        if (Is("onedrive.com") || Is("onedrive.live.com") || Is("1drv.com")) return "microsoftonedrive";
        if (Is("bing.com") || Is("bing.net")) return "microsoftbing";
        if (Is("edge.microsoft.com") || Is("msedge.net")) return "microsoftedge";
        if (Is("microsoft.com") || Is("microsoftonline.com") || Is("microsoft365.com") || Is("office.com") ||
            Is("office365.com") || Is("office.net") || Is("live.com") || Is("msn.com")) return "microsoft";
        if (Is("apple.com") || Is("icloud.com") || Is("mzstatic.com")) return "apple";
        if (Is("github.com") || Is("githubusercontent.com") || Is("githubassets.com")) return "github";
        if (Is("netflix.com") || Is("nflxvideo.net") || Is("nflximg.net")) return "netflix";
        if (Is("spotify.com") || Is("scdn.co")) return "spotify";
        if (Is("discord.com") || Is("discord.gg") || Is("discordapp.com") || Is("discordapp.net")) return "discord";
        if (Is("cloudflare.com") || Is("cloudflare-dns.com") || Is("cloudflareinsights.com")) return "cloudflare";
        if (Is("amazon.com") || Is("amazon.eg") || Is("amazonaws.com")) return "amazon";
        if (Is("reddit.com") || Is("redd.it") || Is("redditstatic.com")) return "reddit";
        if (Is("telegram.org") || Is("t.me")) return "telegram";
        if (Is("snapchat.com") || Is("sc-cdn.net")) return "snapchat";
        if (Is("pinterest.com") || Is("pinimg.com")) return "pinterest";
        if (Is("zoom.us") || Is("zoom.com")) return "zoom";
        if (Is("gmail.com") || Is("mail.google.com")) return "gmail";
        if (Is("facebook.com") || Is("fbcdn.net") || Is("facebook.net") || Is("messenger.com")) return "facebook";
        if (Is("instagram.com") || Is("cdninstagram.com")) return "instagram";
        if (Is("linkedin.com") || Is("licdn.com")) return "linkedin";
        if (Is("tiktok.com") || Is("tiktokcdn.com") || Is("tiktokv.com")) return "tiktok";
        if (Is("x.com") || Is("twitter.com") || Is("twimg.com") || Is("t.co")) return "x";
        if (Is("google.com") || Is("dns.google") || Is("googleapis.com") || Is("gstatic.com") ||
            Is("googleusercontent.com") || Is("googlesyndication.com") || Is("googleadservices.com") || Is("doubleclick.net")) return "google";
        if (Is("youtube.com") || Is("youtu.be") || Is("ytimg.com") || Is("googlevideo.com") || Is("youtube-nocookie.com")) return "youtube";
        if (Is("whatsapp.com") || Is("whatsapp.net")) return "whatsapp";
        return null;
    }

    internal Task<byte[]?> Get(string? domain)
    {
        if(Normalize(domain) is not { } host)return Task.FromResult<byte[]?>(null);
        // Local services must not queue behind slow network favicon requests.
        if(BundledName(host) is { } brand)
        {
            var data=Brands.GetOrAdd(brand,key=>{
                using var asset=typeof(SiteIcons).Assembly.GetManifestResourceStream($"RoutePilot.Sites.{key}.png");
                if(asset==null)return Array.Empty<byte>();
                using var bytes=new MemoryStream();
                asset.CopyTo(bytes);
                return bytes.ToArray();
            });
            return Task.FromResult<byte[]?>(data.Length==0?null:data);
        }
        lock(_gate)
        {
            if(_memory.TryGetValue(host,out var item)&&item.Until>DateTime.UtcNow)return Task.FromResult(item.Data);
            if(_active.TryGetValue(host,out var task))return task;
            if(_active.Count>=128)return Task.FromResult<byte[]?>(null);
            var permit=_permit;
            // Capture before leaving the lock. A preference change may cancel and
            // dispose this source while the work is still queued.
            var token=permit?.Token??CancellationToken.None;
            return _active[host]=Task.Run(async ()=>{
                byte[]? result=null;
                bool fresh=false, acquired=false;
                try
                {
                    await _parallel.WaitAsync(token);
                    acquired=true;
                    var key=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(host)));
                    var path=Path.Combine(folder,key+".png");
                    try
                    {
                        var file=new FileInfo(path);
                        if(file.Exists && file.Length<=MaxBytes)
                        {
                            result=Sanitize(File.ReadAllBytes(path));
                            fresh=file.LastWriteTimeUtc>DateTime.UtcNow.AddDays(-14);
                        }
                    }
                    catch(Exception){ /* Ignore missing or corrupt cache entries. */ }
                    if(!fresh && permit!=null && !token.IsCancellationRequested)
                    {
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(TimeSpan.FromSeconds(5));
                        var pixels=Sanitize(await (fetch??Download)(host,timeout.Token));
                        timeout.Token.ThrowIfCancellationRequested();
                        result=pixels;fresh=true;
                        Directory.CreateDirectory(folder);
                        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                        try
                        {
                            File.WriteAllBytes(temp,pixels);
                            token.ThrowIfCancellationRequested();
                            File.Move(temp,path,true);
                        }
                        finally { File.Delete(temp); }
                    }
                }
                catch(Exception){ /* Preserve the last valid local icon or show the local initial. */ }
                finally
                {
                    if(acquired) _parallel.Release();
                    lock(_gate)
                    {
                        _active.Remove(host);
                        if(permit==_permit)
                        {
                            if(_memory.Count>=1024)_memory.Remove(_memory.Keys.First());
                            _memory[host]=(DateTime.UtcNow.AddMinutes(fresh?720:30),result);
                        }
                    }
                }
                return result;
            });
        }
    }
}
