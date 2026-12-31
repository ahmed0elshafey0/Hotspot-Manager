using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace HotspotManager.Services;

public sealed class GitHubUpdateService
{
    private const string Repository = "ahmed0elshafey0/Hotspot-Manager";
    private static readonly HttpClient Client = CreateClient();
    private readonly HttpClient _metadata;
    private readonly TimeProvider _clock;
    private DateTimeOffset _apiRetry;
    private DateTimeOffset _cacheUntil;
    private ReleaseInfo? _cached;
    internal DateTimeOffset? RetryAt { get; private set; }

    public GitHubUpdateService() : this(Client,TimeProvider.System) { }
    internal GitHubUpdateService(HttpClient metadata,TimeProvider clock) => (_metadata,_clock)=(metadata,clock);
    internal sealed class RateLimitedException(DateTimeOffset retry,Exception? inner=null)
        : HttpRequestException("GitHub release check temporarily limited.",inner)
    {
        public DateTimeOffset Retry { get; }=retry;
    }

    public sealed record ReleaseInfo(Version Version, string Tag, string Name, string Notes, Uri PageUri, Uri AssetUri, string Sha256, long Size);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HotspotManager-Updater/1.0");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        return client;
    }

    public async Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(45));
        cancellationToken = deadline.Token;
        cancellationToken.ThrowIfCancellationRequested();
        var now=_clock.GetUtcNow();
        if(RetryAt is { } retry && retry>now) throw new RateLimitedException(retry);
        RetryAt=null;
        if(_cacheUntil>now) return _cached;
        if(_apiRetry>now) return await PublicReleaseAsync(cancellationToken);
        using var response = await _metadata.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest",
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var headers=response.Headers;
        bool exhausted=headers.TryGetValues("X-RateLimit-Remaining",out var remaining)&&remaining.Contains("0");
        if(response.StatusCode==HttpStatusCode.TooManyRequests ||
           response.StatusCode==HttpStatusCode.Forbidden && (exhausted || headers.RetryAfter!=null ||
           response.ReasonPhrase?.Contains("rate limit",StringComparison.OrdinalIgnoreCase)==true))
        {
            now=_clock.GetUtcNow();
            var next=headers.RetryAfter?.Date ?? now.Add(headers.RetryAfter?.Delta??TimeSpan.FromMinutes(1));
            if(exhausted && headers.TryGetValues("X-RateLimit-Reset",out var values) &&
               long.TryParse(values.FirstOrDefault(),out long seconds) && seconds>0 && seconds<=253402300799)
            {
                var reset=DateTimeOffset.FromUnixTimeSeconds(seconds);
                if(reset>next) next=reset;
            }
            _apiRetry=next>now ? next : now.AddMinutes(1);
            return await PublicReleaseAsync(cancellationToken);
        }
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? throw new InvalidDataException("GitHub release has no tag.");
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()) return null;
        if (!tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version) ||
            version.Build < 0 || version.Revision >= 0 || tag != $"v{version}")
            throw new InvalidDataException($"Release tag '{tag}' is not a supported semantic version.");
        var asset = root.GetProperty("assets").EnumerateArray().FirstOrDefault(item =>
            string.Equals(item.GetProperty("name").GetString(), $"Setup_{version}.exe", StringComparison.OrdinalIgnoreCase));
        if (asset.ValueKind == JsonValueKind.Undefined)
            throw new InvalidDataException($"Release {tag} does not contain Setup_{version}.exe.");
        var digest = asset.TryGetProperty("digest", out var digestElement) ? digestElement.GetString() : null;
        if (string.IsNullOrWhiteSpace(digest) || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("GitHub did not publish a SHA-256 digest for the installer.");
        var download = new Uri(asset.GetProperty("browser_download_url").GetString()!);
        if (digest.Length != 71 || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid GitHub SHA-256 digest.");
        if (download.OriginalString != $"https://github.com/{Repository}/releases/download/{tag}/Setup_{version}.exe")
            throw new InvalidDataException("The release installer URL is not a trusted GitHub HTTPS URL.");
        var page = new Uri(root.GetProperty("html_url").GetString()!);
        return Cache(new ReleaseInfo(version, tag,
            root.TryGetProperty("name", out var name) ? name.GetString() ?? tag : tag,
            root.TryGetProperty("body", out var body) ? body.GetString() ?? string.Empty : string.Empty,
            page, download, digest["sha256:".Length..].ToLowerInvariant(), asset.GetProperty("size").GetInt64()));
    }

    private ReleaseInfo Cache(ReleaseInfo release)
    {
        if(!IsTrusted(release)) throw new InvalidDataException("Invalid release metadata.");
        _cacheUntil=_clock.GetUtcNow().AddMinutes(1);
        return _cached=release;
    }

    // Use only GitHub's own asset digest for the exact installer. Never infer it
    // from release notes or substitute the manifest for the independent check.
    private async Task<ReleaseInfo> PublicReleaseAsync(CancellationToken token)
    {
        const string root="https://github.com/"+Repository+"/releases";
        try
        {
            using var latest=new HttpRequestMessage(HttpMethod.Get,root+"/latest");
            latest.Headers.Accept.ParseAdd("text/html");
            using var page=await _metadata.SendAsync(latest,HttpCompletionOption.ResponseHeadersRead,token);
            page.EnsureSuccessStatusCode();
            var url=page.RequestMessage!.RequestUri!;
            var tag=url.Segments.Last();
            if(!tag.StartsWith('v') || !Version.TryParse(tag[1..],out var version) ||
               version.Build<0 || version.Revision>=0 || url.AbsoluteUri!=$"{root}/tag/v{version}")
                throw new InvalidDataException("Invalid stable release redirect.");
            var file=$"Setup_{version}.exe";
            var asset=new Uri($"{root}/download/{tag}/{file}");
            using var request=new HttpRequestMessage(HttpMethod.Get,$"{root}/expanded_assets/{tag}");
            request.Headers.Accept.ParseAdd("text/fragment+html");
            using var fragment=await _metadata.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,token);
            fragment.EnsureSuccessStatusCode();
            if(fragment.RequestMessage!.RequestUri!=request.RequestUri) throw new InvalidDataException();
            await using var stream=await fragment.Content.ReadAsStreamAsync(token);
            var buffer=new byte[1024*1024+1];
            int count=await stream.ReadAtLeastAsync(buffer,buffer.Length,false,token);
            if(count==buffer.Length) throw new InvalidDataException();
            var html=System.Text.Encoding.UTF8.GetString(buffer,0,count);
            string marker=$"aria-label=\"Copy to clipboard digest for {file}\"";
            var index=html.IndexOf(marker,StringComparison.Ordinal);
            if(index<0 || index!=html.LastIndexOf(marker,StringComparison.Ordinal)) throw new InvalidDataException();
            int start=html.LastIndexOf("<clipboard-copy ",index,StringComparison.Ordinal);
            int end=html.IndexOf('>',index);
            if(start<0 || end<index || html.IndexOf('>',start)!=end) throw new InvalidDataException();
            var value=html[start..end].Split(" value=\"sha256:",StringSplitOptions.None);
            if(value.Length!=2) throw new InvalidDataException();
            if(value[1].IndexOf('"')!=64) throw new InvalidDataException();
            var hash=value[1][..64].ToLowerInvariant();
            if(!hash.All(Uri.IsHexDigit)) throw new InvalidDataException();
            using var sizeRequest=new HttpRequestMessage(HttpMethod.Head,asset);
            using var size=await _metadata.SendAsync(sizeRequest,HttpCompletionOption.ResponseHeadersRead,token);
            size.EnsureSuccessStatusCode();
            return Cache(new(version,tag,tag,"",url,asset,hash,size.Content.Headers.ContentLength??0));
        }
        catch(Exception error) when(error is HttpRequestException or InvalidDataException or IOException)
        {
            RetryAt=_apiRetry;
            throw new RateLimitedException(_apiRetry,error);
        }
    }

    public sealed record Transfer(long Received, long Total, double Speed)
    {
        public int Percent => (int)Math.Min(99, Received * 100 / Total);
    }

    internal static string Amount(double bytes) =>
        bytes >= 1048576 ? FormattableString.Invariant($"{bytes/1048576:0.##} MB")
                         : FormattableString.Invariant($"{bytes/1024:0.##} KB");

    internal static string Remaining(Transfer p)
    {
        if (!double.IsFinite(p.Speed) || p.Speed<=0) return "—";
        long seconds=(long)Math.Min(359999999,Math.Ceiling(Math.Max(0,p.Total-p.Received)/p.Speed));
        return FormattableString.Invariant($"{seconds/3600:00}:{seconds/60%60:00}:{seconds%60:00}");
    }

    // Keep the receipt next to the installer under Program Files. Never accept an
    // executable path or a digest from the per-user preferences file.
    private static string UpdateFolder()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!Path.IsPathFullyQualified(root)) throw new IOException("Program Files is unavailable.");
        return Path.Combine(root,"RoutePilot","Updates");
    }

    internal static void SaveReceipt(string folder,ReleaseInfo release)
    {
        if (!IsTrusted(release)) throw new InvalidDataException("Invalid release metadata.");
        var file=Path.Combine(folder,"pending.json");
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(release));
            File.Move(temp,file,true);
        }
        finally { if(File.Exists(temp))File.Delete(temp); }
    }

    internal static Task<(ReleaseInfo Release,string Path)?> RestorePendingAsync(Version current) =>
        RestorePendingAsync(UpdateFolder(),current);

    internal static async Task<(ReleaseInfo Release,string Path)?> RestorePendingAsync(string folder,Version current)
    {
        var file=Path.Combine(folder,"pending.json");
        if(!File.Exists(file) || new FileInfo(file).Length>1048576) return null;
        ReleaseInfo? release;
        try { release=JsonSerializer.Deserialize<ReleaseInfo>(await File.ReadAllTextAsync(file).ConfigureAwait(false)); }
        catch(JsonException) { return null; }
        if(release?.Version==null || release.AssetUri==null || release.Sha256==null ||
           !IsTrusted(release) || release.Version<=current) return null;
        var path=Path.Combine(folder,$"Setup_{release.Version}.exe");
        if (!File.Exists(path) || new FileInfo(path).Length!=release.Size) return null;
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,81920,true);
        var hash=await SHA256.HashDataAsync(stream).ConfigureAwait(false);
        if (!CryptographicOperations.FixedTimeEquals(hash,Convert.FromHexString(release.Sha256))) return null;
        return (release,path);
    }

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static string Destination(ReleaseInfo r)
    {
        var folder = UpdateFolder();
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, $"Setup_{r.Version}.exe");
    }

    private static string Partial(ReleaseInfo r)
    {
        if (r.Sha256.Length != 64 || !r.Sha256.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid SHA-256.");
        return Destination(r) + "." + r.Sha256 + ".part";
    }

    internal static bool IsTrusted(ReleaseInfo release) =>
        release.Tag == $"v{release.Version}" && release.Version.Build >= 0 && release.Version.Revision < 0 &&
        release.AssetUri.OriginalString == $"https://github.com/{Repository}/releases/download/{release.Tag}/Setup_{release.Version}.exe" &&
        release.Size is > 0 and <= 536870912 && release.Sha256.Length == 64 && release.Sha256.All(Uri.IsHexDigit);

    internal static bool IsInstallCandidate(ReleaseInfo release, string path, Version current) =>
        IsTrusted(release) && release.Version > current && path == Destination(release) &&
        File.Exists(path) && new FileInfo(path).Length == release.Size;

    public static bool CanResume(ReleaseInfo r) => File.Exists(Partial(r));
    public static void Discard(ReleaseInfo r) => File.Delete(Partial(r));

    internal static bool MatchesManifest(string manifest, ReleaseInfo release) =>
        manifest.Trim().Equals($"SHA256: {release.Sha256}  Setup_{release.Version}.exe", StringComparison.OrdinalIgnoreCase);

    public async Task<string> DownloadAndVerifyAsync(ReleaseInfo release, IProgress<Transfer> progress, CancellationToken token)
    {
        if (!await Gate.WaitAsync(0, token)) throw new InvalidOperationException("An update is already downloading.");
        try
        {
            if (!IsTrusted(release))
                throw new InvalidDataException("Invalid release metadata.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            var manifest = await Client.GetStringAsync(new Uri(release.AssetUri, "SHA256SUMS.txt"), timeout.Token);
            if (!MatchesManifest(manifest, release)) throw new InvalidDataException("Release checksums disagree.");
            var temp = Partial(release);
            var path = Destination(release);
            if (File.Exists(path) && new FileInfo(path).Length == release.Size)
            {
                await using var file = File.OpenRead(path);
                var existing = await SHA256.HashDataAsync(file, token);
                if (CryptographicOperations.FixedTimeEquals(existing, Convert.FromHexString(release.Sha256)))
                {
                    File.Delete(temp);
                    SaveReceipt(UpdateFolder(),release);
                    return path;
                }
            }
            try
            {
                await ReceiveAsync(Client, release, temp, progress, token);
                await VerifyAndMoveAsync(temp, path, release.Sha256, token);
                SaveReceipt(UpdateFolder(),release);
                return path;
            }
            catch (InvalidDataException) { File.Delete(temp); throw; }
        }
        finally { Gate.Release(); }
    }

    internal static async Task ReceiveAsync(HttpClient client, ReleaseInfo release, string temp,
        IProgress<Transfer> progress, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        long offset = File.Exists(temp) ? new FileInfo(temp).Length : 0;
        if (offset == release.Size) return; // Still needs verification.
        if (offset > release.Size) offset = 0;
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
        var limit = TimeSpan.FromSeconds(45);
        idle.CancelAfter(limit);
        using var request = new HttpRequestMessage(HttpMethod.Get, release.AssetUri);
        if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, idle.Token);
        if (response.StatusCode == HttpStatusCode.OK) offset = 0;
        else if (response.StatusCode == HttpStatusCode.PartialContent)
        {
            var range = response.Content.Headers.ContentRange;
            if (range?.Unit != "bytes" || range.From != offset || range.To != release.Size - 1 || range.Length != release.Size)
                throw new InvalidDataException("Invalid resume range.");
        }
        else if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable && offset > 0)
        {
            File.Delete(temp);
            await ReceiveAsync(client, release, temp, progress, token);
            return;
        }
        else throw new HttpRequestException($"Installer request failed ({(int)response.StatusCode}).");
        if (response.Content.Headers.ContentLength is long length && length != release.Size - offset)
            throw new InvalidDataException("Installer size changed.");
        await using var input = await response.Content.ReadAsStreamAsync(idle.Token);
        token.ThrowIfCancellationRequested();
        await using var output = new FileStream(temp, offset == 0 ? FileMode.Create : FileMode.Append,
            FileAccess.Write, FileShare.None, 81920, true);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var buffer = new byte[81920];
        long last = offset;
        while (true)
        {
            idle.CancelAfter(limit);
            int count = await input.ReadAsync(buffer, idle.Token);
            if (count == 0) break;
            if (offset + count > release.Size) throw new InvalidDataException("Oversized installer.");
            await output.WriteAsync(buffer.AsMemory(0, count), token);
            offset += count;
            if (clock.ElapsedMilliseconds >= 300 || offset == release.Size)
            {
                progress.Report(new(offset, release.Size, (offset - last) / Math.Max(.001, clock.Elapsed.TotalSeconds)));
                last = offset;
                clock.Restart();
            }
        }
        if (offset != release.Size) throw new EndOfStreamException("Incomplete installer. Retry to resume.");
    }

    internal static async Task VerifyAndMoveAsync(string temporary, string destination, string digest, CancellationToken token)
    {
        await using (var stream = File.OpenRead(temporary))
        {
            var hash = await SHA256.HashDataAsync(stream, token);
            if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromHexString(digest)))
                throw new InvalidDataException("Installer SHA-256 mismatch. The download was rejected.");
        }
        token.ThrowIfCancellationRequested();
        File.Move(temporary, destination, true);
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        var candidateText = candidate.Trim().TrimStart('v', 'V');
        var currentText = current.Trim().TrimStart('v', 'V');
        return Version.TryParse(candidateText, out var next) && Version.TryParse(currentText, out var installed) && next > installed;
    }
}
