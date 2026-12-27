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

    public sealed record ReleaseInfo(Version Version, string Tag, string Name, string Notes, Uri PageUri, Uri AssetUri, string Sha256);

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
        using var response = await Client.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest",
            HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = document.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? throw new InvalidDataException("GitHub release has no tag.");
        var versionText = tag.TrimStart('v', 'V');
        if (!Version.TryParse(versionText, out var version))
            throw new InvalidDataException($"Release tag '{tag}' is not a supported semantic version.");
        var asset = root.GetProperty("assets").EnumerateArray().FirstOrDefault(item =>
            string.Equals(item.GetProperty("name").GetString(), $"Setup_{version}.exe", StringComparison.OrdinalIgnoreCase));
        if (asset.ValueKind == JsonValueKind.Undefined)
            throw new InvalidDataException($"Release {tag} does not contain Setup_{version}.exe.");
        var digest = asset.TryGetProperty("digest", out var digestElement) ? digestElement.GetString() : null;
        if (string.IsNullOrWhiteSpace(digest) || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("GitHub did not publish a SHA-256 digest for the installer.");
        var download = new Uri(asset.GetProperty("browser_download_url").GetString()!);
        if (download.Scheme != Uri.UriSchemeHttps || !download.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The release installer URL is not a trusted GitHub HTTPS URL.");
        var page = new Uri(root.GetProperty("html_url").GetString()!);
        return new ReleaseInfo(version, tag,
            root.TryGetProperty("name", out var name) ? name.GetString() ?? tag : tag,
            root.TryGetProperty("body", out var body) ? body.GetString() ?? string.Empty : string.Empty,
            page, download, digest["sha256:".Length..].ToLowerInvariant());
    }

    public async Task<string> DownloadAndVerifyAsync(ReleaseInfo release, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HotspotManager", "Updates");
        Directory.CreateDirectory(folder);
        var destination = Path.Combine(folder, $"Setup_{release.Version}.exe");
        var temporary = destination + ".download";
        try
        {
            using var response = await Client.GetAsync(release.AssetUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength;
            await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using (var output = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            {
                var buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    received += read;
                    if (total is > 0) progress?.Report((int)Math.Clamp(received * 100 / total.Value, 0, 100));
                }
                await output.FlushAsync(cancellationToken);
            }
            await using var verifyStream = File.OpenRead(temporary);
            var actualHash = Convert.ToHexString(await SHA256.HashDataAsync(verifyStream, cancellationToken)).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actualHash), Convert.FromHexString(release.Sha256)))
                throw new InvalidDataException("Installer SHA-256 does not match the digest published by GitHub. The file was rejected.");
            File.Move(temporary, destination, true);
            progress?.Report(100);
            return destination;
        }
        finally { try { if (File.Exists(temporary)) File.Delete(temporary); } catch { } }
    }

    public static bool IsNewerVersion(string candidate, string current)
    {
        var candidateText = candidate.Trim().TrimStart('v', 'V');
        var currentText = current.Trim().TrimStart('v', 'V');
        return Version.TryParse(candidateText, out var next) && Version.TryParse(currentText, out var installed) && next > installed;
    }
}
