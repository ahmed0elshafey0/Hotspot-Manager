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
        old?.Cancel();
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

    // Follow only the canonical www alias. Every hop is HTTPS and goes
    // through the same public-address check and pinned TLS connection.
    internal static bool AllowedHop(Uri uri,string domain) =>
        uri.IsAbsoluteUri && uri.Scheme=="https" && uri.Port==443 && uri.UserInfo.Length==0 &&
        (uri.Host==domain || uri.Host=="www."+domain || "www."+uri.Host==domain);

    private static async Task<byte[]> Download(string domain,CancellationToken token)
    {
        var hosts=domain.Split('.').Length==2 ? new[]{domain,"www."+domain} : new[]{domain};
        var tried=new HashSet<Uri>();
        foreach(var host in hosts)
        {
            var url=new Uri($"https://{host}/favicon.ico");
            for(int hop=0;hop<3 && AllowedHop(url,domain) && tried.Add(url);hop++)
            {
                try
                {
                    using var response=await Client.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,token);
                    if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 &&
                        response.Headers.Location is { } next)
                    {
                        url=new Uri(url,next);
                        continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK || response.Content.Headers.ContentLength>MaxBytes ||
                       response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() is not
                       ("image/png" or "image/x-icon" or "image/vnd.microsoft.icon" or "image/ico" or "application/octet-stream"))
                        break;
                    await using var stream=await response.Content.ReadAsStreamAsync(token);
                    using var output=new MemoryStream();
                    var chunk=new byte[8192];
                    int read;
                    while((read=await stream.ReadAsync(chunk,token))>0)
                    {
                        if(output.Length+read>MaxBytes)throw new InvalidDataException();
                        output.Write(chunk,0,read);
                    }
                    return Sanitize(output.ToArray());
                }
                catch(Exception ex) when(ex is HttpRequestException or IOException or InvalidDataException or NotSupportedException or UriFormatException)
                { break; }
            }
        }
        throw new InvalidDataException();
    }

    private static byte[]? Bundled(string host)
    {
        foreach(var name in new[]{"facebook.com","instagram.com","linkedin.com","tiktok.com","x.com"})
        {
            if(host!=name && !host.EndsWith("."+name,StringComparison.Ordinal))continue;
            using var stream=typeof(SiteIcons).Assembly.GetManifestResourceStream("RoutePilot.Icons."+name);
            if(stream==null)return null;
            using var data=new MemoryStream();
            stream.CopyTo(data);
            return Sanitize(data.ToArray());
        }
        return null;
    }

    // Decode only bounded, uncompressed 24/32-bit ICO DIBs. Never pass the
    // remote container to an OS-selected codec.
    private static BitmapSource DecodeBitmap(ReadOnlySpan<byte> frame)
    {
        if(frame.Length<40 || BinaryPrimitives.ReadInt32LittleEndian(frame)!=40 ||
           BinaryPrimitives.ReadUInt16LittleEndian(frame[12..])!=1 ||
           BinaryPrimitives.ReadInt32LittleEndian(frame[16..])!=0 ||
           BinaryPrimitives.ReadInt32LittleEndian(frame[32..])!=0)throw new InvalidDataException();
        int width=BinaryPrimitives.ReadInt32LittleEndian(frame[4..]);
        int both=BinaryPrimitives.ReadInt32LittleEndian(frame[8..]);
        int bits=BinaryPrimitives.ReadUInt16LittleEndian(frame[14..]);
        if(width is <1 or >256 || both is <2 or >512 || both%2!=0 || bits is not (24 or 32))throw new InvalidDataException();
        int height=both/2,stride=((width*bits+31)/32)*4,maskStride=((width+31)/32)*4;
        int mask=40+height*stride;
        if(frame.Length<mask)throw new InvalidDataException();
        var pixels=new byte[width*height*4];
        bool alpha=false;
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            int src=40+(height-1-y)*stride+x*(bits/8),dst=(y*width+x)*4;
            frame.Slice(src,bits/8).CopyTo(pixels.AsSpan(dst));
            alpha|=pixels[dst+3]!=0;
        }
        if(!alpha)
        {
            if(frame.Length<mask+height*maskStride)throw new InvalidDataException();
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
                pixels[(y*width+x)*4+3]=(frame[mask+(height-1-y)*maskStride+x/8] & (0x80>>(x%8)))==0?(byte)255:(byte)0;
        }
        return BitmapSource.Create(width,height,96,96,System.Windows.Media.PixelFormats.Bgra32,null,pixels,width*4);
    }

    internal static byte[] Sanitize(byte[] data)
    {
        if(data.Length is <33 or >MaxBytes)throw new InvalidDataException();
        ReadOnlySpan<byte> png=data;
        if(png[..4].SequenceEqual(new byte[]{0,0,1,0}))
        {
            var count=BinaryPrimitives.ReadUInt16LittleEndian(png[4..]);
            if(count is 0 or >64 || png.Length<6+16*count)throw new InvalidDataException();
            var frames=new List<(int Score,int Offset,int Size)>();
            for(int i=0;i<count;i++)
            {
                var entry=png[(6+16*i)..];
                var offset=BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);
                var size=BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
                if(offset<6+16*count||size<33||size>png.Length||offset>png.Length-size)continue;
                int width=entry[0]==0?256:entry[0];
                frames.Add((width>=32?width-32:512-width,offset,size));
            }
            foreach(var candidate in frames.OrderBy(f=>f.Score).Take(8))
            {
                var frame=png.Slice(candidate.Offset,candidate.Size);
                try { return frame[0]==137 ? Sanitize(frame.ToArray()) : Encode(DecodeBitmap(frame)); }
                catch(Exception ex) when(ex is InvalidDataException or FileFormatException or NotSupportedException) { }
            }
            throw new InvalidDataException();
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

    internal Task<byte[]?> Get(string? domain)
    {
        if(Normalize(domain) is not { } host)return Task.FromResult<byte[]?>(null);
        lock(_gate)
        {
            if(_memory.TryGetValue(host,out var item)&&item.Until>DateTime.UtcNow)return Task.FromResult(item.Data);
            if(_active.TryGetValue(host,out var task))return task;
            if(_active.Count>=128)return Task.FromResult<byte[]?>(null);
            var permit=_permit;
            return _active[host]=Task.Run(async ()=>{
                byte[]? result=null;
                bool fresh=false;
                await _parallel.WaitAsync();
                try
                {
                    if(Bundled(host) is { } builtIn)
                    {
                        result=builtIn;fresh=true;
                        return result;
                    }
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
                    if(!fresh && permit!=null && !permit.IsCancellationRequested)
                    {
                        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(permit.Token);
                        timeout.CancelAfter(TimeSpan.FromSeconds(5));
                        var pixels=fetch==null?await Download(host,timeout.Token):Sanitize(await fetch(host,timeout.Token));
                        timeout.Token.ThrowIfCancellationRequested();
                        result=pixels;fresh=true;
                        Directory.CreateDirectory(folder);
                        File.WriteAllBytes(path+".tmp",pixels);
                        File.Move(path+".tmp",path,true);
                    }
                }
                catch(Exception){ /* Preserve the last valid local icon or show the globe. */ }
                finally
                {
                    _parallel.Release();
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
