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

    internal static async Task Run()
    {
        var uri = new Uri("https://example.invalid/test");
        var release = new GitHubUpdateService.ReleaseInfo(new Version(1,0,37),"v1.0.37","","",uri,uri,new string('a',64),4);
        if (!GitHubUpdateService.MatchesManifest($"SHA256: {release.Sha256}  Setup_1.0.37.exe\r\n",release) ||
            GitHubUpdateService.MatchesManifest($"SHA256: {release.Sha256}  Setup_1.0.36.exe",release))
            throw new Exception("Wrong manifest selection");
        var path = Path.GetTempFileName();
        try
        {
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
