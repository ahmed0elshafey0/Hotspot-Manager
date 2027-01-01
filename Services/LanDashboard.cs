using HotspotManager.Engine;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace HotspotManager.Services;

internal sealed record WebCommand(string Action, string? Mac = null, string? Domain = null, long Id = 0,
    bool Enabled = false, string? Down = null, string? Up = null, decimal Value = 0, string? Period = null,
    string? Route = null, Guid Rule = default, string[]? Clients = null, int Days = 0, int Start = 0, int End = 0, string? Alias = null, DateTime? From = null, DateTime? To = null, DashboardPolicyEdit? Policy = null, Guid RouteToken = default,
    Guid DeviceToken = default, bool DevicesOnly = false, string? Unit = null,
    HostPreferences? ExpectedPreferences = null, string? Preference = null, bool? PreferenceValue = null, bool Consent = false,
    string? Ssid = null, string? Passphrase = null, string? Current = null, decimal? SessionAmount = null,
    string? Appearance = null)
{
    public override string ToString() => Action;
}

internal sealed record SessionOptions(int IdleMinutes=10,int MaxHours=12,bool AllowRemember=true,bool Renew=true,bool LogoutOnIdle=true)
{
    internal bool Valid => IdleMinutes is >=1 and <=1440 && MaxHours is >=1 and <=168 &&
        (!LogoutOnIdle || IdleMinutes<=MaxHours*60);
    internal long Expiry(long now,long hardLimit) => LogoutOnIdle ? Math.Min(hardLimit,now+IdleMinutes*60000L) : hardLimit;
}

internal sealed class LanDashboard : IAsyncDisposable
{
    private readonly WebApplication _server;
    private readonly X509Certificate2 _certificate;
    private sealed record Session(Guid Id, string Address, long Started, long Activity, long Until, long Maximum, bool Weak, DashboardAccount User);
    private sealed record SecurityChange(string Current, string? Next = null, SessionOptions? Options = null);
    private sealed record Revoke(Guid Id);
    // Kestrel counts HTTP/1.1 chunk framing towards its wire limit. Keep a separate
    // hard cap on decoded bytes, before parsing, even when Content-Length is absent.
    private static async Task<ReadOnlyMemory<byte>> ReadChunkedAsync(HttpRequest request, int limit, CancellationToken token)
    {
        var data = new System.Buffers.ArrayBufferWriter<byte>(16384);
        while (true)
        {
            // Probe EOF without doubling a full buffer.
            Memory<byte> buffer = data.WrittenCount == limit ? new byte[1] : data.GetMemory();
            int count = await request.Body.ReadAsync(buffer[..Math.Min(buffer.Length, limit - data.WrittenCount + 1)], token);
            if (count == 0) return data.WrittenMemory;
            if (count > limit - data.WrittenCount)
                throw new Microsoft.AspNetCore.Http.BadHttpRequestException("Upload exceeds the byte limit.", 413);
            data.Advance(count);
        }
    }

    private const int BackupLimit = 16 * 1024 * 1024;
    private readonly SemaphoreSlim _transferGate = new(1,1);
    private readonly SemaphoreSlim _credentialGate = new(1,1);
    private readonly Dictionary<string,Session> _sessions = new();
    private readonly Queue<long> _attempts = new();
    private volatile bool _closed;
    private readonly object _shutdown = new();
    private Task? _stopped;
    public Uri Url { get; }
    public System.Net.IPNetwork Subnet { get; }
    public string Info { get; }

    internal static IEnumerable<UnicastIPAddressInformation> Addresses() =>
        NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(a => Private(a.Address));

    internal static bool Private(IPAddress address) => address.GetAddressBytes() is
        [10,_,_,_] or [192,168,_,_] or [172, >= 16 and <= 31,_,_];

    // Existing custom credentials can still sign in to rotate their password.
    internal static bool ValidNewPassword(string? password) =>
        ValidPassword(password) && password!.Trim().Length >= 8;

    internal static bool UsesFactoryPassword(string credential)
    {
        var secret = Convert.FromBase64String(credential);
        return secret.Length == 48 && CryptographicOperations.FixedTimeEquals(Hash("admin", secret[..16]), secret[16..]);
    }

    internal static bool ValidPassword(string? password) =>
        password is { Length: >= 3 and <= 128 } && !string.IsNullOrWhiteSpace(password);

    internal static string CreateCredential(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        return Convert.ToBase64String(salt.Concat(Hash(password,salt)).ToArray());
    }

    private static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password,salt,600000,HashAlgorithmName.SHA256,32);

    public bool UsesTrustedCertificate { get; }
    public string Fingerprint => _certificate.GetCertHashString(HashAlgorithmName.SHA256);
    public byte[] ExportPublicCertificate() => _certificate.Export(X509ContentType.Cert);

    internal static bool MatchesServer(X509Certificate2 candidate, IPAddress ip)
    {
        return candidate.HasPrivateKey && candidate.NotBefore <= DateTime.Now &&
            candidate.NotAfter > DateTime.Now.AddDays(1) &&
            candidate.Extensions.OfType<X509BasicConstraintsExtension>().All(b=>!b.CertificateAuthority) &&
            candidate.Extensions.OfType<X509EnhancedKeyUsageExtension>().Any(e=>
                e.EnhancedKeyUsages.Cast<Oid>().Any(oid=>oid.Value=="1.3.6.1.5.5.7.3.1")) &&
            candidate.Extensions.OfType<X509SubjectAlternativeNameExtension>().Any(san=>
                san.EnumerateIPAddresses().Contains(ip));
    }

    private static X509Certificate2? TrustedCertificate(IPAddress ip)
    {
        // Only use an exact IP SAN and a valid server-authentication chain.
        if (!OperatingSystem.IsWindows() || IPAddress.IsLoopback(ip)) return null;
        using var store = new X509Store(StoreName.My,StoreLocation.CurrentUser);
        try
        {
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            var candidates=store.Certificates;
            try
            {
                foreach (var cert in candidates.Cast<X509Certificate2>().OrderByDescending(c=>c.NotAfter))
                {
                    try
                    {
                        if (!MatchesServer(cert,ip)) continue;
                        using var chain=new X509Chain();
                        chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.1"));
                        chain.ChainPolicy.RevocationMode=X509RevocationMode.Offline;
                        chain.ChainPolicy.DisableCertificateDownloads=true;
                        if (chain.Build(cert)) return new X509Certificate2(cert);
                    }
                    catch (CryptographicException) { /* Skip invalid certificates in the personal store. */ }
                }
            }
            finally { foreach (var cert in candidates) cert.Dispose(); }
        }
        catch (CryptographicException) { /* No personal store available. */ }
        return null;
    }

    private static X509Certificate2 Certificate(IPAddress ip)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HotspotManager");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir,$"lan-{ip}.bin");
        if (OperatingSystem.IsWindows() && File.Exists(file))
        {
            var cert = new X509Certificate2(ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser),
                (string?)null,X509KeyStorageFlags.UserKeySet);
            if (cert.NotAfter > DateTime.Now.AddDays(1)) return cert;
            cert.Dispose();
        }
        using var key = RSA.Create(3072);
        var request = new CertificateRequest("CN=RoutePilot LAN",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(ip);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") },false));
        var result = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddDays(365));
        if (!OperatingSystem.IsWindows()) return result; // standalone loopback checks
        using (result)
        {
            var pfx = result.Export(X509ContentType.Pfx);
            File.WriteAllBytes(file,ProtectedData.Protect(pfx,null,DataProtectionScope.CurrentUser));
            return new X509Certificate2(pfx,(string?)null,X509KeyStorageFlags.UserKeySet);
        }
    }

    private sealed class SessionEndedException : Exception { }
    private sealed record Login(string Username,string Password,bool Browser=false,bool Remember=false);

    public LanDashboard(UnicastIPAddressInformation lan, int port, string credential, Func<WebCommand,Action,Task<object>> execute, Func<string>? theme = null, Func<string>? language = null, Func<string,Action,Task>? persist = null, Func<long>? clock = null, SessionOptions? sessionOptions=null,
        DashboardAccounts? accounts=null, Func<string,Action,Task<object>>? clientSummary=null,Action<string,string>? audit=null,
        Func<SessionOptions,Action,Task>? persistOptions=null, Func<DeviceTransfer,Action,Task<object>>? transfer=null)
    {
        void Log(string name,string action)
        {
            try { audit?.Invoke(name,action); } catch(Exception e) { System.Diagnostics.Trace.TraceError(e.Message); }
        }
        var options=sessionOptions??new SessionOptions();
        if (!options.Valid) throw new ArgumentException("Invalid session settings");
        string cookieName="__Host-RoutePilot-"+port;
        CookieOptions Cookie(bool persistCookie=false) => new()
        {
            Secure=true,HttpOnly=true,SameSite=SameSiteMode.Strict,Path="/",
            MaxAge=persistCookie?TimeSpan.FromHours(options.MaxHours):null
        };
        var ip = lan.Address;
        bool loopback = IPAddress.IsLoopback(ip) && ip.Equals(IPAddress.Loopback);
        if ((!Private(ip) && !loopback) || port is < 1024 or > 65535) throw new ArgumentException("Choose a private IPv4 and port 1024–65535.");
        var secret = Convert.FromBase64String(credential);
        if (secret.Length != 48) throw new ArgumentException("Reset the web password.");
        var network = ip.GetAddressBytes().Zip(lan.IPv4Mask.GetAddressBytes(),(a,b)=>(byte)(a&b)).ToArray();
        Subnet = new System.Net.IPNetwork(new IPAddress(network),lan.PrefixLength);
        Url = new Uri($"https://{ip}:{port}");
        var origin = Url.GetLeftPart(UriPartial.Authority);
        var trusted = TrustedCertificate(ip);
        UsesTrustedCertificate = trusted != null;
        _certificate = trusted ?? Certificate(ip);
        Info = $"{origin}    ·    admin\nSHA-256   {Fingerprint}";
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o =>
        {
            o.AddServerHeader = false;
            o.Limits.MaxConcurrentConnections = 32;
            o.Limits.MaxRequestBodySize = 16384;
            o.Listen(ip,port,l => l.UseHttps(_certificate));
        });
        _server = builder.Build();
        using var reader = new StreamReader(typeof(LanDashboard).Assembly.GetManifestResourceStream("RoutePilot.Web")!);
        var html = reader.ReadToEnd();
        _server.Run(async context =>
        {
            var req = context.Request;
            var res = context.Response;
            res.Headers.CacheControl = "no-store";
            res.Headers["X-Content-Type-Options"] = "nosniff";
            var nonce=Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
            res.Headers["Referrer-Policy"] = "no-referrer";
            res.Headers["Content-Security-Policy"] = $"default-src 'none'; script-src 'nonce-{nonce}'; style-src 'unsafe-inline'; img-src data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            var remote = context.Connection.RemoteIpAddress;
            if (_closed || remote == null || !(loopback ? remote.Equals(ip) : Private(remote) && Subnet.Contains(remote)) || req.Host.Value != $"{ip}:{port}")
            { res.StatusCode = 403; return; }
            if (req.Method == "GET" && req.Path == "/language")
            {
                await res.WriteAsync(language?.Invoke()=="ar" ? "ar" : "en");
                return;
            }
            if (req.Method == "GET" && req.Path == "/")
            {
                res.ContentType = "text/html; charset=utf-8";
                var palette = (theme?.Invoke() ?? "redwood") switch { "blue" => "blue", "dark" => "dark", "redwood" => "redwood", _ => "mint" };
                await res.WriteAsync(html.Replace("data-remember=\"yes\"", options.AllowRemember?"data-remember=\"yes\"":"data-remember=\"no\"").Replace("<script>", $"<script nonce=\"{nonce}\">").Replace("data-desktop=\"ar\"", language?.Invoke()=="ar" ? "data-desktop=\"ar\"" : "data-desktop=\"en\"").Replace("data-theme=\"redwood\"", $"data-theme=\"{palette}\""));
                return;
            }
            if (req.Method != "POST" || req.Headers.Origin.ToString() != origin || !req.HasJsonContentType())
            { res.StatusCode = 403; return; }
            try
            {
                var now = clock?.Invoke() ?? Environment.TickCount64;
                if (req.Path == "/login")
                {
                    lock (_attempts)
                    {
                        while (_attempts.TryPeek(out var t) && now-t > 60000) _attempts.Dequeue();
                        if (_attempts.Count >= 8) { res.StatusCode=429; return; }
                        _attempts.Enqueue(now);
                    }
                    var login = await req.ReadFromJsonAsync<Login>();
                    await _credentialGate.WaitAsync(context.RequestAborted);
                    try
                    {
                    if (login==null || string.IsNullOrEmpty(login.Username) || !ValidPassword(login.Password))
                    { res.StatusCode=401;return; }
                    var user=login.Username=="admin" ? new DashboardAccount("admin","","Administrator",true) :
                        accounts?.Find(login.Username);
                    var loginSecret=user is not null && user.Username!="admin" ? Convert.FromBase64String(user.Credential) : secret;
                    var valid=loginSecret.Length==48 && CryptographicOperations.FixedTimeEquals(Hash(login.Password,loginSecret[..16]),loginSecret[16..]);
                    if (!valid || login.Password == "admin" || user is not {Enabled:true} || (user.Username!="admin" && user.Role is not ("Client" or "Viewer" or "Operator")))
                    { res.StatusCode=401; return; }
                    if(user.Username!="admin") await accounts!.RecordLogin(user);
                    Log(user.Username,"login");
                    var sessionId=Guid.NewGuid();
                    var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                    bool weak = !ValidNewPassword(login.Password);
                    now=clock?.Invoke() ?? Environment.TickCount64;
                    long maximum=now+options.MaxHours*3600000L;
                    lock (_sessions)
                    {
                        if (login.Browser && req.Cookies.TryGetValue(cookieName,out var prior))
                            _sessions.Remove("Cookie "+prior);
                        if (_sessions.Count >= 32) _sessions.Remove(_sessions.MinBy(p=>p.Value.Until).Key);
                        _sessions[(login.Browser?"Cookie ":"Bearer ")+token] =
                            new Session(sessionId,remote.ToString(),now,now,options.Expiry(now,maximum),maximum,weak,user with { Credential="" });
                    }
                    if (login.Browser)
                    {
                        res.Cookies.Append(cookieName,token,Cookie(login.Remember && options.AllowRemember));
                        await res.WriteAsJsonAsync(new {weak,sessionId,user.Username,user.Role,user.ManageRules});
                    }
                    else await res.WriteAsJsonAsync(new {token,weak});
                    }
                    finally { _credentialGate.Release(); }
                    return;
                }
                var auth = req.Headers.Authorization.ToString();
                if (auth.Length==0) auth="Cookie "+req.Cookies[cookieName];
                else if(!auth.StartsWith("Bearer ",StringComparison.Ordinal)) {res.StatusCode=401;return;}
                Session current;
                lock (_sessions)
                {
                    foreach (var key in _sessions.Where(pair=>pair.Value.Until<=now).Select(pair=>pair.Key).ToArray())
                        _sessions.Remove(key);
                    if (!_sessions.TryGetValue(auth,out var found) || found.Address!=remote.ToString())
                    { res.StatusCode=401;return; }
                    if(auth.StartsWith("Cookie ",StringComparison.Ordinal) && req.Path!="/resume" &&
                        req.Headers["X-RoutePilot-Session"].ToString()!=found.Id.ToString())
                    {res.StatusCode=401;return;}
                    if(found.User.Role!="Administrator" && !(req.Path=="/workbook" && found.User.CanExecute("reports")) && req.Path!="/api" && req.Path!="/resume" && req.Path!="/activity" && req.Path!="/logout")
                    { res.StatusCode=403;return; }
                    current=found;
                    if (req.Path=="/logout")
                    {
                        _sessions.Remove(auth);
                        if(auth.StartsWith("Cookie ",StringComparison.Ordinal))res.Cookies.Delete(cookieName,Cookie());
                        res.StatusCode=204;return;
                    }
                    if (req.Path=="/activity")
                    {
                        current = found with { Activity=now, Until=options.Renew?options.Expiry(now,found.Maximum):found.Until };
                        _sessions[auth]=current;
                    }
                    if(req.Path=="/revoke-others")
                    {
                        foreach(var key in _sessions.Keys.Where(key=>key!=auth).ToArray()) _sessions.Remove(key);
                        res.StatusCode=204;return;
                    }
                }
                // A request can wait in the desktop dispatcher after authentication.
                // Recheck immediately before reading or changing desktop state.
                void RequireLiveSession()
                {
                    lock (_sessions)
                    {
                        if (_closed || context.RequestAborted.IsCancellationRequested ||
                            !_sessions.TryGetValue(auth,out var session) || session.Id != current.Id ||
                            session.Until <= (clock?.Invoke() ?? Environment.TickCount64))
                            throw new SessionEndedException();
                    }
                }
                if(req.Path=="/resume" || req.Path=="/activity")
                {
                    await res.WriteAsJsonAsync(new { current.Weak,sessionId=current.Id,current.User.Username,current.User.Role,current.User.ManageRules, remainingMs=current.Until-now });
                    return;
                }
                if (req.Path=="/certificate")
                {
                    RequireLiveSession();
                    var certificate=ExportPublicCertificate();
                    res.ContentType="application/pkix-cert";
                    res.Headers.ContentDisposition="attachment; filename=RoutePilot.cer";
                    RequireLiveSession();
                    await res.Body.WriteAsync(certificate,context.RequestAborted);
                    return;
                }
                if (req.Path=="/workbook")
                {
                    // The browser sends the exact filtered rows it has already received.
                    // This endpoint has no database, file path or formula inputs.
                    if (!_transferGate.Wait(0)) { res.StatusCode=409; return; }
                    try
                    {
                        const int limitBytes=4*1024*1024;
                        if (req.ContentLength is 0 or >limitBytes) { res.StatusCode=413; return; }
                        var feature=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                        if (feature==null || feature.IsReadOnly) { res.StatusCode=400; return; }
                        feature.MaxRequestBodySize=req.ContentLength.HasValue ? limitBytes : limitBytes+65536;
                        using var doc=req.ContentLength.HasValue
                            ? await System.Text.Json.JsonDocument.ParseAsync(req.Body,cancellationToken:context.RequestAborted)
                            : System.Text.Json.JsonDocument.Parse(await ReadChunkedAsync(req,limitBytes,context.RequestAborted));
                        var sheet=doc.RootElement.GetProperty("rows");
                        var rtl=doc.RootElement.GetProperty("rtl").GetBoolean();
                        if(sheet.GetArrayLength() is <2 or >10001 || sheet[0].GetArrayLength() is <1 or >20)
                        {res.StatusCode=400;return;}
                        var columns=sheet[0].GetArrayLength();
                        var table=new List<string[]>(sheet.GetArrayLength());
                        foreach(var row in sheet.EnumerateArray())
                        {
                            context.RequestAborted.ThrowIfCancellationRequested();
                            if(row.GetArrayLength()!=columns) {res.StatusCode=400;return;}
                            var values=row.EnumerateArray().Select(v=>v.GetString()??"").ToArray();
                            if(values.Any(v=>v.Length>32767)) {res.StatusCode=400;return;}
                            table.Add(values);
                        }
                        RequireLiveSession();
                        using var buffer=new MemoryStream();
                        ReportWorkbook.Write(buffer,table,rtl,context.RequestAborted);
                        RequireLiveSession();
                        buffer.Position=0;
                        res.ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
                        res.Headers.ContentDisposition="attachment; filename=RoutePilot.xlsx";
                        await buffer.CopyToAsync(res.Body,context.RequestAborted);
                        return;
                    }
                    finally { _transferGate.Release(); }
                }
                if ((req.Path.StartsWithSegments("/devices") || req.Path.StartsWithSegments("/maintenance")) && transfer != null)
                {
                    if (!await _transferGate.WaitAsync(0, context.RequestAborted)) { res.StatusCode=409; return; }
                    try
                    {
                        RequireLiveSession();
                        if (req.Path == "/devices/export" || req.Path == "/devices/profile-export")
                        {
                            bool profileExport=req.Path=="/devices/profile-export";
                            var data = await transfer(new(profileExport ? "exportProfile" : "export",current.Id), RequireLiveSession);
                            var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(data);
                            if (bytes.Length > BackupLimit) { res.StatusCode=413; return; }
                            RequireLiveSession();
                            res.ContentType = "application/json";
                            res.Headers.ContentDisposition = profileExport ? "attachment; filename=RoutePilot-Profile.json" : "attachment; filename=RoutePilot-Devices.json";
                            await res.Body.WriteAsync(bytes,context.RequestAborted);
                            Log(current.User.Username,profileExport ? "exported profile" : "exported devices");
                            return;
                        }
                        if (req.Path == "/devices/preview" || req.Path == "/devices/profile-preview")
                        {
                            if (req.ContentLength is 0 or >BackupLimit) { res.StatusCode=413; return; }
                            var limit = context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                            if (limit == null || limit.IsReadOnly) { res.StatusCode=400; return; }
                            limit.MaxRequestBodySize = req.ContentLength.HasValue ? BackupLimit : BackupLimit+65536;
                            var utf8 = new System.Text.UTF8Encoding(true,true);
                            string json;
                            if (req.ContentLength.HasValue)
                            {
                                using var input = new StreamReader(req.Body,utf8,false,4096,true);
                                json = await input.ReadToEndAsync(context.RequestAborted);
                            }
                            else
                            {
                                var bytes = await ReadChunkedAsync(req,BackupLimit,context.RequestAborted);
                                if (bytes.Span.StartsWith(utf8.Preamble)) bytes=bytes[utf8.Preamble.Length..];
                                json = utf8.GetString(bytes.Span);
                            }
                            var profile = req.Path=="/devices/profile-preview" ? MainWindow.ReadProfile(json) : null;
                            var backup = profile?.Backup ?? MainWindow.ReadDeviceBackup(json);
                            var preview = await transfer(new("preview",current.Id,backup,Profile:profile),RequireLiveSession);
                            RequireLiveSession();
                            await res.WriteAsJsonAsync(preview);
                            return;
                        }
                        if (req.Path == "/maintenance/preview")
                        {
                            var scope = await req.ReadFromJsonAsync<MaintenanceScope>();
                            var review = await transfer(new("review",current.Id, Scope:scope),RequireLiveSession);
                            RequireLiveSession();
                            await res.WriteAsJsonAsync(review);
                            return;
                        }
                        bool maintain = req.Path == "/maintenance/apply";
                        if (!maintain && req.Path != "/devices/apply") { res.StatusCode=404; return; }
                        var change = await req.ReadFromJsonAsync<ImportConfirmation>();
                        if (change is not { Confirm: true } || change.Ticket == Guid.Empty || !ValidPassword(change.Current))
                        { res.StatusCode=400; return; }
                        lock (_attempts)
                        {
                            while (_attempts.TryPeek(out var t) && now-t > 60000) _attempts.Dequeue();
                            if (_attempts.Count >= 8) { res.StatusCode=429; return; }
                            _attempts.Enqueue(now);
                        }
                        await _credentialGate.WaitAsync(context.RequestAborted);
                        try
                        {
                            RequireLiveSession();
                            if (!CryptographicOperations.FixedTimeEquals(Hash(change.Current,secret[..16]),secret[16..]))
                            { res.StatusCode=400; return; }
                            RequireLiveSession();
                            var applied = await transfer(new(maintain ? "maintain" : "apply",current.Id,Ticket:change.Ticket,
                                RestoreAccess:change.RestoreAccess),RequireLiveSession);
                            Log(current.User.Username, maintain ? "confirmed maintenance" : change.RestoreAccess ? "imported devices and access" : "imported devices");
                            await res.WriteAsJsonAsync(applied);
                        }
                        finally { _credentialGate.Release(); }
                        return;
                    }
                    finally { _transferGate.Release(); }
                }
                if (req.Path=="/users" && accounts!=null)
                {
                    var edit=await req.ReadFromJsonAsync<AccountEdit>();
                    await _credentialGate.WaitAsync(context.RequestAborted);
                    try
                    {
                        RequireLiveSession();
                        if(edit!=null)
                        {
                            await accounts.Save(edit, RequireLiveSession);
                            var username=edit.Username.Trim().ToLowerInvariant();
                            lock(_sessions)
                                foreach(var key in _sessions.Where(p=>string.Equals(p.Value.User.Username,username,StringComparison.OrdinalIgnoreCase)).Select(p=>p.Key).ToArray())
                                    _sessions.Remove(key);
                            Log(current.User.Username,"account "+username+" "+edit.Role+(edit.Enabled?" enabled":" disabled"));
                        }
                        RequireLiveSession();
                        await res.WriteAsJsonAsync(accounts.Summary());
                    }
                    finally { _credentialGate.Release(); }
                    return;
                }
                if (req.Path == "/sessions")
                {
                    object items;
                    lock (_sessions) items = _sessions.Where(p=>p.Value.Until > now).Select(p=>new {
                        p.Value.Id, p.Value.Address, p.Value.User.Username,p.Value.User.Role,current=p.Key==auth,
                        login=DateTimeOffset.UtcNow.AddMilliseconds(p.Value.Started-now),
                        activity=DateTimeOffset.UtcNow.AddMilliseconds(p.Value.Activity-now),
                        expires=DateTimeOffset.UtcNow.AddMilliseconds(p.Value.Until-now),seconds=(p.Value.Until-now)/1000
                    }).ToArray();
                    await res.WriteAsJsonAsync(items);
                    return;
                }
                if (req.Path == "/revoke")
                {
                    var revoke = await req.ReadFromJsonAsync<Revoke>();
                    lock (_sessions)
                    {
                        RequireLiveSession();
                        var key = _sessions.FirstOrDefault(p=>p.Value.Id == revoke?.Id).Key;
                        if (key != null) _sessions.Remove(key);
                    }
                    res.StatusCode=204;
                    return;
                }
                if (req.Path == "/session-options")
                {
                    SessionOptions snapshot;
                    lock (_sessions) snapshot = options;
                    await res.WriteAsJsonAsync(snapshot);
                    return;
                }
                var changeOptions = req.Path == "/save-session-options" && persistOptions != null;
                if (req.Path == "/password" && persist != null || changeOptions)
                {
                    var update = await req.ReadFromJsonAsync<SecurityChange>();
                    if (update == null || !ValidPassword(update.Current) ||
                        (changeOptions ? update.Options is not { Valid: true } : !ValidNewPassword(update.Next)))
                    { res.StatusCode=400; return; }
                    lock (_attempts)
                    {
                        while (_attempts.TryPeek(out var t) && now-t > 60000) _attempts.Dequeue();
                        if (_attempts.Count >= 8) { res.StatusCode=429; return; }
                        _attempts.Enqueue(now);
                    }
                    await _credentialGate.WaitAsync(context.RequestAborted);
                    try
                    {
                        lock (_sessions) if (!_sessions.TryGetValue(auth,out var live) || live.Until<=(clock?.Invoke()??Environment.TickCount64))
                        { res.StatusCode=401; return; }
                        if (!CryptographicOperations.FixedTimeEquals(Hash(update.Current,secret[..16]),secret[16..]))
                        { res.StatusCode=400; return; }
                        RequireLiveSession();
                        if (changeOptions)
                        {
                            var next = update.Options!;
                            await persistOptions!(next, RequireLiveSession);
                            lock (_sessions)
                            {
                                options = next;
                                _sessions.Clear();
                            }
                            Log(current.User.Username, "session settings changed");
                        }
                        else
                        {
                            var credential = CreateCredential(update.Next!);
                            RequireLiveSession();
                            await persist!(credential, RequireLiveSession);
                            secret = Convert.FromBase64String(credential);
                            lock (_sessions) _sessions.Clear();
                            Log(current.User.Username, "password changed");
                        }
                        res.Cookies.Delete(cookieName,Cookie());
                        res.StatusCode=204;
                    }
                    finally { _credentialGate.Release(); }
                    return;
                }
                if (req.Path != "/api") { res.StatusCode=404; return; }
                var command = await req.ReadFromJsonAsync<WebCommand>();
                if (_closed || command == null) { res.StatusCode=400; return; }
                RequireLiveSession();
                if (!current.User.CanExecute(command.Action)) { res.StatusCode=403;return; }
                if (current.User.Role=="Client")
                {
                    if(clientSummary==null || current.User.Device==null) { res.StatusCode=403;return; }
                    await res.WriteAsJsonAsync(await clientSummary(current.User.Device,RequireLiveSession));
                    return;
                }
                if (command.Action is "wifiCredentials" or "wifiLimit" or "reviewNetwork" or "repairDhcp")
                {
                    if (current.User.Role!="Administrator" || !command.Consent || !ValidPassword(command.Current))
                    { res.StatusCode=400; return; }
                    lock (_attempts)
                    {
                        while (_attempts.TryPeek(out var t) && now-t > 60000) _attempts.Dequeue();
                        if (_attempts.Count >= 8) { res.StatusCode=429; return; }
                        _attempts.Enqueue(now);
                    }
                    await _credentialGate.WaitAsync(context.RequestAborted);
                    try
                    {
                        RequireLiveSession();
                        if (!CryptographicOperations.FixedTimeEquals(Hash(command.Current!,secret[..16]),secret[16..]))
                        { res.StatusCode=400; return; }
                        RequireLiveSession();
                        command = command with { Current=null };
                    }
                    finally { _credentialGate.Release(); }
                }
                var response = await execute(command,RequireLiveSession);
                if(command.Action is not ("state" or "reports" or "icons" or "updateStatus" or "health")) Log(current.User.Username,command.Action);
                RequireLiveSession();
                if (command.Action=="reports")
                    await res.WriteAsJsonAsync(response,ReportNumbers.Options,context.RequestAborted);
                else await res.WriteAsJsonAsync(response);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex) when (!res.HasStarted && ex.StatusCode==413) { res.StatusCode=413; }
            catch (SharingBusyException) when (!res.HasStarted) { res.StatusCode=423; }
            catch (DashboardConflictException) when (!res.HasStarted) { res.StatusCode=409; }
            catch (SessionEndedException) when (!res.HasStarted) { res.StatusCode=401; }
            catch (Exception) when (!res.HasStarted) { res.StatusCode=400; }
        });
    }

    public async Task StartAsync()
    {
        await _server.StartAsync();
        using var handler = new HttpClientHandler
        {
            UseProxy = false, AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_,cert,_,_) => cert != null && cert.RawData.AsSpan().SequenceEqual(_certificate.RawData)
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
        if (!(await client.GetStringAsync(Url)).Contains("RoutePilot"))
            throw new InvalidOperationException("The local HTTPS check did not return the RoutePilot sign-in page.");
    }
    public ValueTask DisposeAsync()
    {
        lock (_shutdown) return new(_stopped ??= StopAsync());
    }

    private async Task StopAsync()
    {
        _closed = true;
        lock (_sessions) _sessions.Clear();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        try
        {
            await _server.StopAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            System.Diagnostics.Trace.TraceWarning("Dashboard requests did not drain before shutdown.");
        }
        finally
        {
            try { await _server.DisposeAsync().ConfigureAwait(false); }
            finally
            {
                _certificate.Dispose();
                lock (_sessions) _sessions.Clear();
            }
        }
    }
}
