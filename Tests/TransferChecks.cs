using System.Net;
using System.Net.Http.Headers;
using HotspotManager.Services;

internal sealed class TransferChecks(bool range) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.Headers.Range?.ToString() != "bytes=2-") throw new Exception("Missing Range");
        var response = new HttpResponseMessage(range ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(range ? [3,4] : [1,2,3,4])
        };
        if (range) response.Content.Headers.ContentRange = new ContentRangeHeaderValue(2,3,4);
        return Task.FromResult(response);
    }

    private sealed class FaultStream(CancellationTokenSource? pause) : MemoryStream([1,2])
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (Position==0) return base.ReadAsync(buffer, token);
            pause?.Cancel();
            token.ThrowIfCancellationRequested();
            throw new IOException("Connection lost");
        }
    }

    private sealed class FaultHandler(CancellationTokenSource? pause) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var content = new StreamContent(new FaultStream(pause));
            content.Headers.ContentLength = 4;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=content });
        }
    }

    private sealed class RangeFault(bool retry) : HttpMessageHandler
    {
        public int Calls {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Calls++;
            if(Calls==1 && request.Headers.Range?.ToString()!="bytes=2-")throw new Exception("Resume offset");
            if(retry && Calls==1)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
            if(retry)
            {
                if(Calls!=2 || request.Headers.Range!=null) throw new Exception("Unbounded range retry");
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3,4])});
            }
            var response=new HttpResponseMessage(HttpStatusCode.PartialContent){Content=new ByteArrayContent([2,3,4])};
            response.Content.Headers.ContentRange=new ContentRangeHeaderValue(1,3,4);
            return Task.FromResult(response);
        }
    }

    internal static async Task Run()
    {
        var uri = new Uri("https://example.invalid/test");
        var release = new GitHubUpdateService.ReleaseInfo(new Version(1,0,37),"v1.0.37","","",uri,uri,new string('a',64),4);
        if (!GitHubUpdateService.MatchesManifest($"SHA256: {release.Sha256}  Setup_1.0.37.exe\r\n",release) ||
            GitHubUpdateService.MatchesManifest($"SHA256: {release.Sha256}  Setup_1.0.36.exe",release))
            throw new Exception("Wrong manifest selection");
        if (GitHubUpdateService.Amount(524288)!="512 KB" || GitHubUpdateService.Amount(1572864)!="1.5 MB" ||
            GitHubUpdateService.Remaining(new(0,36611,10))!="01:01:02" ||
            GitHubUpdateService.Remaining(new(0,90000,1))!="25:00:00" ||
            GitHubUpdateService.Remaining(new(0,50,0))!="—") throw new Exception("Transfer units or duration");
        var folder=Directory.CreateTempSubdirectory("RoutePilot-pending-");
        try
        {
            var fixture=Path.Combine(folder.FullName,"Setup_1.0.37.exe");
            byte[] data=[1,2,3,4];
            await File.WriteAllBytesAsync(fixture,data);
            var trusted=release with {
                AssetUri=new Uri("https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/download/v1.0.37/Setup_1.0.37.exe"),
                Sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)) };
            GitHubUpdateService.SaveReceipt(folder.FullName,trusted);
            var prior=new Version(1,0,36);
            if ((await GitHubUpdateService.RestorePendingAsync(folder.FullName,prior))?.Path!=fixture ||
                await GitHubUpdateService.RestorePendingAsync(folder.FullName,trusted.Version)!=null)
                throw new Exception("Offline restore or installed version");
            await File.WriteAllBytesAsync(fixture,[1,2,3,5]);
            if(await GitHubUpdateService.RestorePendingAsync(folder.FullName,prior)!=null)
                throw new Exception("Changed installer accepted");
            await File.WriteAllTextAsync(Path.Combine(folder.FullName,"pending.json"),"{");
            if(await GitHubUpdateService.RestorePendingAsync(folder.FullName,prior)!=null)
                throw new Exception("Invalid receipt accepted");
            Console.WriteLine("Transfer units, whole seconds, offline restore and changed installer rejection passed");
        }
        finally { folder.Delete(true); }
        var path = Path.GetTempFileName();
        try
        {
            if (GitHubUpdateService.IsTrusted(release) ||
                !GitHubUpdateService.IsTrusted(release with { AssetUri = new Uri("https://github.com/ahmed0elshafey0/Hotspot-Manager/releases/download/v1.0.37/Setup_1.0.37.exe") }))
                throw new Exception("Release origin");
            foreach(var retry416 in new[]{true,false})
            {
                File.WriteAllBytes(path,[1,2]);
                using var handler=new RangeFault(retry416);
                using var client=new HttpClient(handler);
                try
                {
                    await GitHubUpdateService.ReceiveAsync(client,release,path,new Progress<GitHubUpdateService.Transfer>(),default);
                    if(!retry416||handler.Calls!=2||!File.ReadAllBytes(path).SequenceEqual(new byte[]{1,2,3,4}))
                        throw new Exception("Range fallback failed");
                }
                catch(InvalidDataException) when (!retry416)
                {
                    if(!File.ReadAllBytes(path).SequenceEqual(new byte[]{1,2}))throw new Exception("Invalid range damaged partial");
                }
            }
            Console.WriteLine("Updater rejected shifted ranges and handled 416 in one retry");
            foreach (var pause in new[]{true,false})
            {
                File.WriteAllBytes(path,[]);
                using var source = new CancellationTokenSource();
                using var broken = new HttpClient(new FaultHandler(pause ? source : null));
                var observer = new Progress<GitHubUpdateService.Transfer>();
                try
                {
                    await GitHubUpdateService.ReceiveAsync(broken,release,path,observer,source.Token);
                    throw new Exception("Fault ignored");
                }
                catch (OperationCanceledException) when (pause && source.IsCancellationRequested) { }
                catch (IOException) when (!pause) { }
                if (!File.ReadAllBytes(path).SequenceEqual(new byte[]{1,2})) throw new Exception("Partial lost");
                using var retry = new HttpClient(new TransferChecks(true));
                await GitHubUpdateService.ReceiveAsync(retry,release,path,observer,default);
                if (!File.ReadAllBytes(path).SequenceEqual(new byte[]{1,2,3,4})) throw new Exception("Retry failed");
            }
            foreach (var range in new[] {true,false})
            {
                using var client = new HttpClient(new TransferChecks(range));
                File.WriteAllBytes(path,[1,2]);
                var progress = new Progress<GitHubUpdateService.Transfer>();
                try
                {
                    await GitHubUpdateService.ReceiveAsync(client,release,path,progress,new CancellationToken(true));
                    throw new Exception("Cancellation ignored");
                }
                catch (OperationCanceledException) { }
                await GitHubUpdateService.ReceiveAsync(client,release,path,progress,default);
                if (!File.ReadAllBytes(path).SequenceEqual(new byte[]{1,2,3,4})) throw new Exception("Unexpected bytes");
            }
        }
        finally { File.Delete(path); }
    }
}
