using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Security.Cryptography.X509Certificates;
using HotspotManager.Services;

internal static class WebChecks
{
    private static async Task WorkbookByteLimit(HttpClient client)
    {
        // Valid UTF-8 JSON on both sides of the byte boundary, independent of the row/cell limits.
        const int limit = 4 * 1024 * 1024;
        var body = new byte[limit + 1];
        body.AsSpan().Fill((byte)' ');
        System.Text.Encoding.UTF8.GetBytes("""{"rtl":true,"rows":[["Name"],["جهاز"]]}""", body);
        foreach (bool chunked in new[] { false, true })
        foreach (int size in new[] { limit + 1, limit })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/workbook")
            {
                Content = new ByteArrayContent(body, 0, size)
            };
            request.Content.Headers.ContentType = new("application/json");
            request.Headers.TransferEncodingChunked = chunked;
            request.Headers.ExpectContinue = !chunked;
            using var response = await client.SendAsync(request);
            if (size > limit)
            {
                if ((int)response.StatusCode != 413)
                    throw new Exception($"Workbook limit returned {response.StatusCode}, chunked={chunked}");
                continue;
            }
            if (response.StatusCode != HttpStatusCode.OK)
                throw new Exception($"Exact workbook boundary returned {response.StatusCode}, chunked={chunked}");
            using var package = new System.IO.Compression.ZipArchive(await response.Content.ReadAsStreamAsync());
            using var sheet = package.GetEntry("xl/worksheets/report.xml").Open();
            if (!System.Xml.Linq.XDocument.Load(sheet).Root.Value.Contains("جهاز"))
                throw new Exception("Workbook boundary lost Arabic data");
        }
        Console.WriteLine("Workbook 4 MiB byte boundary with content length and chunked uploads passed");
    }

    internal static async Task Run()
    {
        if (LanDashboard.Private(IPAddress.Parse("8.8.8.8")) || !LanDashboard.Private(IPAddress.Parse("192.168.1.160")))
            throw new Exception("Invalid dashboard network boundary");
        var loopback = NetworkInterface.GetAllNetworkInterfaces().SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .First(a => a.Address.Equals(IPAddress.Loopback));
        using var reservation = new TcpListener(IPAddress.Loopback,0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        string origin = $"https://127.0.0.1:{port}";
        if (!LanDashboard.UsesFactoryPassword(LanDashboard.CreateCredential("admin")) ||
            LanDashboard.UsesFactoryPassword(LanDashboard.CreateCredential("custom-password")) ||
            LanDashboard.ValidNewPassword("admin") || LanDashboard.ValidNewPassword(" 1234567 ") ||
            !LanDashboard.ValidNewPassword("12345678") || !LanDashboard.ValidPassword("abc") ||
            !LanDashboard.ValidPassword("123") || !LanDashboard.ValidPassword("أبج") ||
            LanDashboard.ValidPassword("12") || LanDashboard.ValidPassword("   ") ||
            LanDashboard.ValidPassword(new string('a',129)))
            throw new Exception("Web password limits");
        var reviewToken=Guid.NewGuid();
        var review=new WebCommand("reviewNetwork",RouteToken:reviewToken,Preference:"repairDhcp",Consent:true);
        HotspotManager.MainWindow.CheckNetworkReview(review,reviewToken,true,false);
        try { HotspotManager.MainWindow.CheckNetworkReview(review,reviewToken,true,true);throw new Exception("Busy repair"); }
        catch(HotspotManager.SharingBusyException) { }
        try { HotspotManager.MainWindow.CheckNetworkReview(review,reviewToken,false,false);throw new Exception("Wired repair"); }
        catch(DashboardConflictException) { }
        try { HotspotManager.MainWindow.CheckNetworkReview(review with {Preference="resetRouting"},Guid.NewGuid(),true,false);throw new Exception("Stale reset"); }
        catch(DashboardConflictException) { }
        foreach(string operation in new[]{"repairDhcp","resetRouting"})
        {
            var reviewRequest=review with {Preference=operation};
            foreach(var invalid in new[]{reviewRequest with {Consent=false},reviewRequest with {RouteToken=Guid.Empty},reviewRequest with {RouteToken=Guid.NewGuid()}})
            {
                try { HotspotManager.MainWindow.CheckNetworkReview(invalid,reviewToken,true,false); throw new Exception("Unsafe review "+operation); }
                catch(DashboardConflictException) { }
            }
            try { HotspotManager.MainWindow.CheckNetworkReview(reviewRequest,reviewToken,true,true); throw new Exception("Overlapping review "+operation); }
            catch(HotspotManager.SharingBusyException) { }
        }
        var password = "123";
        var versions = new DeviceEdits();
        var snapshot = new HotspotManager.Engine.DeviceTrafficSnapshot { DeviceKey = "fixture" };
        Guid Version() => versions.Version(snapshot,"Alias","Monthly",true,null);
        var original = Version();
        snapshot.DownloadKbps = 45;
        snapshot.SessionReceivedBytes = 120;
        DeviceEdits.Require(original,Version(),false);
        snapshot.UploadLimitMbps = 5;
        var current = Version();
        void Conflict(Guid supplied, bool editing)
        {
            try { DeviceEdits.Require(supplied,current,editing); }
            catch (DashboardConflictException) { return; }
            throw new Exception("Unprotected dashboard edit");
        }
        Conflict(original,false);
        Conflict(current,true);
        Conflict(Guid.Empty,false);
        snapshot = new() { DeviceKey = "fixture", UploadLimitMbps = 5 };
        if (current == Version()) throw new Exception("Reused token after rediscovery");
        current = Version();
        versions.Retain(Array.Empty<string>());
        if (current == Version()) throw new Exception("Removed device retained a token");
        int actions = 0;
        string saved = null;
        SessionOptions savedOptions = null;
        long tick = 0;
        const string fixtureMac="02:00:00:00:00:11";
        var policies=new HotspotManager.Engine.GroupPolicies();
        var change=new DashboardPolicyEdit(DashboardPolicyEdit.Version(policies),"Day",Down:2,Up:1);
        change.Apply(policies,true);
        try { change.Apply(policies,true);throw new Exception("Accepted stale profile"); }
        catch(InvalidOperationException) { }
        var group=new DashboardPolicyEdit(DashboardPolicyEdit.Version(policies),"Group A",Members:[fixtureMac],
            ProfileId:policies.Profiles.Single().Id,ShareSpeed:true,AfterDown:0.4,AfterUp:0.2,Shared:true,AllowanceMb:1.5m,RenewalDay:2,CarryOver:true);
        group.Apply(policies,false);
        var move=group with { Name="Group B",Revision=DashboardPolicyEdit.Version(policies) };
        policies.Groups[0]=policies.Groups[0] with { Used=4321 };
        move.Apply(policies,false);
        policies.Reconcile(_=>new Dictionary<string,long>{{fixtureMac,4321}});
        if(policies.Groups[0].Used!=0 || policies.Groups[0].Members.Length!=0 ||
            policies.For(fixtureMac) is not { Name:"Group B",Used:4321,Allowance:1572864,ShareSpeed:true,AfterDown:0.4,AfterUp:0.2 })
            throw new Exception("Expected WAN usage to follow the member");
        var selected=policies.For(fixtureMac);
        var profileId=selected.ProfileId.Value;
        var groupCommand=new DashboardPolicyEdit(DashboardPolicyEdit.Version(policies),selected.Name,selected.Id);
        try { (groupCommand with {Id=profileId}).Manage(policies,"deleteProfile"); throw new Exception("Deleted linked profile"); }
        catch(InvalidOperationException) { }
        groupCommand.Manage(policies,"resetGroup");
        policies.Reconcile(_=>new Dictionary<string,long>{{fixtureMac,4321}});
        if(policies.For(fixtureMac).Used!=0) throw new Exception("Reset recharged old group bytes");
        try { groupCommand.Manage(policies,"resetGroup"); throw new Exception("Replayed group reset"); }
        catch(DashboardConflictException) { }
        foreach(var item in policies.Groups.ToArray())
            (groupCommand with {Id=item.Id,Revision=DashboardPolicyEdit.Version(policies)}).Manage(policies,"deleteGroup");
        (groupCommand with {Id=profileId,Revision=DashboardPolicyEdit.Version(policies)}).Manage(policies,"deleteProfile");
        if(policies.Groups.Count!=0 || policies.Profiles.Count!=0) throw new Exception("Group or profile remained");
        Console.WriteLine("Web profiles, concurrent changes and group movement passed");
        bool expireWhileQueued=false;
        string storedAccounts="[]";
        void BeforeSave(Action validate)
        {
            if(expireWhileQueued) Interlocked.Add(ref tick,600000);
            validate();
        }
        var accounts=new DashboardAccounts([],(users,validate)=>{
            BeforeSave(validate);
            storedAccounts=JsonSerializer.Serialize(users);
            return Task.CompletedTask;
        },m=>Task.FromResult(m==fixtureMac));
        await using var dash = new LanDashboard(loopback,port,LanDashboard.CreateCredential(password),
            (command,requireSession) =>
            {
                if (command.Action=="reports" && command.Period=="exact")
                    return Task.FromResult<object>(new { TotalBytes=9007199254740993L, Small=42L, Minimum=long.MinValue });
                if (command.Action=="delayed") Interlocked.Add(ref tick,600000);
                requireSession();
                if(command.Current!=null || command.ToString().Contains("wifi-test-secret")) throw new Exception("Credential forwarded to dispatcher or log");
                if(command.Action=="limits") DeviceEdits.Require(command.DeviceToken,current,false);
                return Task.FromResult<object>(new { count = ++actions });
            }, () => "redwood", () => "en", (value,validate) => { BeforeSave(validate); saved = value; return Task.CompletedTask; }, () => Interlocked.Read(ref tick),
            persistOptions:(options,validate)=>{ validate(); savedOptions=options; return Task.CompletedTask; },
            transfer:DeviceTransferChecks.Handle,
            accounts:accounts,clientSummary:(mac,requireSession)=>{requireSession();return Task.FromResult<object>(new { own=mac });});
        await dash.StartAsync();
        using var key = ECDsa.Create();
        var request = new CertificateRequest("CN=Dashboard test",key,HashAlgorithmName.SHA256);
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") },false));
        using var server = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddDays(7));
        if (!LanDashboard.MatchesServer(server,IPAddress.Loopback) || LanDashboard.MatchesServer(server,IPAddress.Parse("192.168.1.1")))
            throw new Exception("Dashboard certificate must match the selected IP");
        using var exported = new X509Certificate2(dash.ExportPublicCertificate());
        if (exported.HasPrivateKey || !dash.Info.EndsWith(exported.GetCertHashString(HashAlgorithmName.SHA256)))
            throw new Exception("Public certificate export must match the live fingerprint without a private key");
        if (dash.Url.AbsoluteUri != origin + "/" || !dash.Subnet.Contains(IPAddress.Loopback) ||
            dash.Subnet.Contains(IPAddress.Parse("192.168.1.201")))
            throw new Exception("Incorrect dashboard URL or firewall scope");
        using var handler = new HttpClientHandler
        {
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_,cert,_,_) =>
                cert != null && dash.Info.EndsWith(cert.GetCertHashString(HashAlgorithmName.SHA256), StringComparison.Ordinal)
        };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(origin) };
        using var pageResponse=await client.GetAsync("/");
        var page=await pageResponse.Content.ReadAsStringAsync();
        var policy=pageResponse.Headers.GetValues("Content-Security-Policy").Single();
        if (!policy.Contains("script-src 'nonce-") || !page.Contains("<script nonce=") ||
            await client.GetStringAsync("/language")!="en") throw new Exception("Language or CSP");

        if (!page.Contains("RoutePilot") || !page.Contains("data-theme=\"redwood\"")) throw new Exception("Missing themed dashboard");
        await BrowserChecks.Run(page);
        var query = new { action = "state" };
        var login = new { username = "admin", password };
        if ((await client.PostAsJsonAsync("/login",login)).StatusCode != HttpStatusCode.Forbidden)
            throw new Exception("Missing origin check");
        client.DefaultRequestHeaders.Add("Origin",origin);
        if ((await client.PostAsJsonAsync("/api",query)).StatusCode != HttpStatusCode.Unauthorized ||
            (await client.PostAsJsonAsync("/login",new { username = "admin",password = password+"x" })).StatusCode != HttpStatusCode.Unauthorized)
            throw new Exception("Unauthorized dashboard request");
        var response = await client.PostAsJsonAsync("/login",login);
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        client.DefaultRequestHeaders.Authorization = new("Bearer",token);
        (await client.PostAsJsonAsync("/api",query)).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/logout",query)).EnsureSuccessStatusCode();
        if ((await client.PostAsJsonAsync("/api",query)).StatusCode != HttpStatusCode.Unauthorized || actions != 1)
            throw new Exception("Session revocation failed");
        var fresh = await client.PostAsJsonAsync("/login",login);
        var body = await fresh.Content.ReadFromJsonAsync<JsonElement>();
        if (!body.GetProperty("weak").GetBoolean()) throw new Exception("Weak password warning missing");
        client.DefaultRequestHeaders.Authorization = new("Bearer",body.GetProperty("token").GetString());
        var sessions = await (await client.PostAsJsonAsync("/sessions",query)).Content.ReadFromJsonAsync<JsonElement>();
        if (sessions.GetArrayLength()!=1 || sessions[0].TryGetProperty("token",out _)) throw new Exception("Session list");
        if ((await client.PostAsJsonAsync("/password",new { current=password,next="admin" })).StatusCode!=HttpStatusCode.BadRequest || saved!=null)
            throw new Exception("Weak replacement password accepted");
        if ((await client.PostAsJsonAsync("/password",new { current="wrong",next="new-password" })).StatusCode!=HttpStatusCode.BadRequest || saved!=null)
            throw new Exception("Invalid current password must not change credentials");
        (await client.PostAsJsonAsync("/password",new { current=password,next="new-password" })).EnsureSuccessStatusCode();
        if (saved == null || saved=="new-password" || (await client.PostAsJsonAsync("/api",query)).StatusCode!=HttpStatusCode.Unauthorized ||
            (await client.PostAsJsonAsync("/login",login)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Credential rotation");
        var rotated = await client.PostAsJsonAsync("/login",new { username="admin",password="new-password" });
        rotated.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Authorization = new("Bearer",
            (await rotated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        Interlocked.Exchange(ref tick, 599999);
        (await client.PostAsJsonAsync("/api",query)).EnsureSuccessStatusCode();
        Interlocked.Increment(ref tick);
        if ((await client.PostAsJsonAsync("/api",query)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Session expiry");
        client.DefaultRequestHeaders.Authorization=null;
        if (new SessionOptions(0,12).Valid || new SessionOptions(121,2).Valid ||
            new SessionOptions(10,1).Expiry(3599000,3600000)!=3600000 ||
            new SessionOptions(10,1,LogoutOnIdle:false).Expiry(10,3600000)!=3600000)
            throw new Exception("Session policy validation");
        var browserLogin=await client.PostAsJsonAsync("/login",new { username="admin",password="new-password",browser=true,remember=true });
        browserLogin.EnsureSuccessStatusCode();
        var browserSession=await browserLogin.Content.ReadFromJsonAsync<JsonElement>();
        var cookie=browserLogin.Headers.GetValues("Set-Cookie").Single().ToLowerInvariant();
        if (!new[]{"__host-","secure","httponly","samesite=strict","max-age="}.All(cookie.Contains) ||
            browserSession.TryGetProperty("token",out _))
            throw new Exception("Unsafe cookie or exposed browser token");
        (await client.PostAsJsonAsync("/resume",query)).EnsureSuccessStatusCode();
        if ((await client.PostAsJsonAsync("/activity",query)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Stale browser session binding");
        client.DefaultRequestHeaders.Add("X-RoutePilot-Session",browserSession.GetProperty("sessionId").GetString());
        client.DefaultRequestHeaders.Remove("Origin");
        if ((await client.PostAsJsonAsync("/activity",query)).StatusCode!=HttpStatusCode.Forbidden)
            throw new Exception("Cookie CSRF");
        client.DefaultRequestHeaders.Add("Origin",origin);
        Interlocked.Add(ref tick,500000);
        (await client.PostAsJsonAsync("/activity",query)).EnsureSuccessStatusCode();
        Interlocked.Add(ref tick,500000);
        (await client.PostAsJsonAsync("/resume",query)).EnsureSuccessStatusCode();
        Interlocked.Add(ref tick,100000);
        if ((await client.PostAsJsonAsync("/resume",query)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Background checks extended an idle cookie");
        var temporary=await client.PostAsJsonAsync("/login",new { username="admin",password="new-password",browser=true });
        temporary.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Remove("X-RoutePilot-Session");
        client.DefaultRequestHeaders.Add("X-RoutePilot-Session",(await temporary.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetString());
        if (temporary.Headers.GetValues("Set-Cookie").Single().Contains("max-age",StringComparison.OrdinalIgnoreCase))
            throw new Exception("Persistent cookie without consent");
        (await client.PostAsJsonAsync("/logout",query)).EnsureSuccessStatusCode();
        if ((await client.PostAsJsonAsync("/resume",query)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Cookie logout");
        Interlocked.Add(ref tick,61000);
        Console.WriteLine("Secure browser cookies, CSRF, absolute and idle limits, activity and revocation passed");
        async Task<string> SignIn(string user,string pass)
        {
            var result=await client.PostAsJsonAsync("/login",new { username=user,password=pass });
            result.EnsureSuccessStatusCode();
            return (await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
        }
        var admin=await SignIn("admin","new-password");
        client.DefaultRequestHeaders.Authorization=new("Bearer",admin);
        using(var publicCertificate=new X509Certificate2(await (await client.PostAsJsonAsync("/certificate",query)).Content.ReadAsByteArrayAsync()))
            if(publicCertificate.HasPrivateKey || publicCertificate.GetCertHashString(HashAlgorithmName.SHA256)!=dash.Fingerprint)
                throw new Exception("Certificate export did not match the public listener certificate");
        using(var exactReport=await client.PostAsJsonAsync("/api",new { action="reports",period="exact" }))
        {
            var exact=await exactReport.Content.ReadFromJsonAsync<JsonElement>();
            if (exact.GetProperty("totalBytes").GetString()!="9007199254740993" ||
                exact.GetProperty("minimum").GetString()!="-9223372036854775808" || exact.GetProperty("small").GetInt64()!=42)
                throw new Exception("Report number precision lost in HTTPS response");
        }
        var largeRows=Enumerable.Range(0,10001).Select(i=>new[] { "جهاز "+i,"9007199254740993" }).ToArray();
        using(var invalidWorkbook=await client.PostAsJsonAsync("/workbook",new {rtl=true,rows=largeRows.Append(largeRows[0])}))
            if (invalidWorkbook.StatusCode!=HttpStatusCode.BadRequest) throw new Exception("Workbook row guard");
        using(var fullWorkbook=await client.PostAsJsonAsync("/workbook",new {rtl=true,rows=largeRows}))
        {
            fullWorkbook.EnsureSuccessStatusCode();
            using var package=new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(await fullWorkbook.Content.ReadAsByteArrayAsync()));
            using var data=package.GetEntry("xl/worksheets/report.xml").Open();
            var xml=System.Xml.Linq.XDocument.Load(data);
            var cells=xml.Descendants(xml.Root.Name.Namespace+"row").ToList();
            if(cells.Count!=largeRows.Length || cells[^1].Value!=string.Concat(largeRows[^1]))
                throw new Exception("Large workbook truncated");
        }
        Console.WriteLine("Workbook row cap, transfer gate recovery and final Arabic row passed");
        await WorkbookByteLimit(client);
        await DeviceTransferChecks.Loopback(client);
        Interlocked.Add(ref tick,61000);
        foreach (var action in new[]{"wifiCredentials","wifiLimit","reviewNetwork","repairDhcp"})
        {
            var before=actions;
            var command=action=="reviewNetwork" ? review with {Current="wrong-password"} :
                new WebCommand(action, Consent:true, Current:"wrong-password",Passphrase:"wifi-test-secret");
            if ((await client.PostAsJsonAsync("/api",command)).StatusCode!=HttpStatusCode.BadRequest || actions!=before)
                throw new Exception("Missing reauthentication for "+action);
            var accepted=await client.PostAsJsonAsync("/api",command with { Current="new-password" });
            accepted.EnsureSuccessStatusCode();
            if(actions!=before+1 || (await accepted.Content.ReadAsStringAsync()).Contains("wifi-test-secret"))
                throw new Exception("Command dispatch or response for "+action);
        }
        Interlocked.Add(ref tick,61000);
        foreach (var role in new[]{"Viewer","Operator","Client"})
        {
            client.DefaultRequestHeaders.Authorization=new("Bearer",admin);
            string username=role.ToLowerInvariant();
            var edit=new AccountEdit(username,role,true,"test-pass",fixtureMac);
            var create=await client.PostAsJsonAsync("/users",edit);
            create.EnsureSuccessStatusCode();
            if ((await create.Content.ReadAsStringAsync()).Contains("credential",StringComparison.OrdinalIgnoreCase))
                throw new Exception("Account hash leaked");
            if ((await client.PostAsJsonAsync("/users",edit with { Username=username.ToUpperInvariant() })).StatusCode!=HttpStatusCode.BadRequest)
                throw new Exception("Duplicate username accepted");
            var revision=(await create.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
                .Single(u=>u.GetProperty("username").GetString()==username).GetProperty("revision").GetGuid();
            var userToken=await SignIn(username,"test-pass");
            client.DefaultRequestHeaders.Authorization=new("Bearer",userToken);
            var workbook=await client.PostAsJsonAsync("/workbook",new {rtl=true, rows=new[]{new[]{"Name"},new[]{"=literal & جهاز 📡\u0001 _x0001_"}}});
            if(role=="Client")
            {
                if(workbook.StatusCode!=HttpStatusCode.Forbidden) throw new Exception("Client workbook access");
            }
            else
            {
                workbook.EnsureSuccessStatusCode();
                using var archive=new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(await workbook.Content.ReadAsByteArrayAsync()));
                using var sheet=new System.IO.StreamReader(archive.GetEntry("xl/worksheets/report.xml").Open());
                var xml=sheet.ReadToEnd();
                if(!xml.Contains("=literal &amp; جهاز 📡_x0001_ _x005F_x0001_")||!xml.Contains("rightToLeft=\"1\"")||xml.Contains("<f>"))
                    throw new Exception("Invalid or unsafe web workbook");
            }
            foreach (var endpoint in new[]{"certificate","devices/profile-preview","devices/profile-export","maintenance/preview","maintenance/apply","devices/export","devices/preview","devices/apply","users","password","revoke-others","sessions","session-options","save-session-options"})
                if ((await client.PostAsJsonAsync("/"+endpoint,query)).StatusCode!=HttpStatusCode.Forbidden)
                    throw new Exception("Restricted endpoint "+endpoint);
            foreach (var action in new[]{"reviewNetwork","repairDhcp","health","wifiCredentials","wifiLimit","updateStatus","updateControl","start","stop","cancelRestore","master","global","resetGroup","deleteGroup","deleteProfile","preference"})
                if ((await client.PostAsJsonAsync("/api",new {action})).StatusCode!=HttpStatusCode.Forbidden)
                    throw new Exception("Restricted command "+action);
            foreach (var action in new[]{"access","saveGroup","saveProfile"})
            {
                var mutation=await client.PostAsJsonAsync("/api",new {action});
                if (mutation.IsSuccessStatusCode!=(role=="Operator"))throw new Exception("Operator boundary "+action);
            }
            var stale=await client.PostAsJsonAsync("/api",new {action="limits",deviceToken=original});
            var acceptedLimit=await client.PostAsJsonAsync("/api",new {action="limits",deviceToken=current});
            if(stale.StatusCode!=(role=="Operator"?HttpStatusCode.Conflict:HttpStatusCode.Forbidden) ||
                acceptedLimit.StatusCode!=(role=="Operator"?HttpStatusCode.OK:HttpStatusCode.Forbidden))
                throw new Exception("Device edit authorization or conflict " + role);
            var state=await client.PostAsJsonAsync("/api",new {action="state",mac="unrelated",devicesOnly=true});
            state.EnsureSuccessStatusCode();
            if(role=="Client" && ((await state.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("own").GetString()!=fixtureMac ||
                (await client.PostAsJsonAsync("/api",new {action="reports"})).StatusCode!=HttpStatusCode.Forbidden))
                throw new Exception("Client scope");
            client.DefaultRequestHeaders.Authorization=new("Bearer",admin);
            var disable=edit with { Existing=true, Enabled=false,Password=null,Revision=revision };
            (await client.PostAsJsonAsync("/users",disable)).EnsureSuccessStatusCode();
            var lastSave=storedAccounts;
            if ((await client.PostAsJsonAsync("/users",disable with { Enabled=true })).StatusCode!=HttpStatusCode.Conflict ||
                lastSave!=storedAccounts || accounts.Find(username).Enabled) throw new Exception("Stale account re-enabled");
            client.DefaultRequestHeaders.Authorization=new("Bearer",userToken);
            if ((await client.PostAsJsonAsync("/api",query)).StatusCode!=HttpStatusCode.Unauthorized)
                throw new Exception("Disabled account retained a session");
        }
        client.DefaultRequestHeaders.Authorization=new("Bearer",admin);
        var initialOptions=await (await client.PostAsJsonAsync("/session-options",query)).Content.ReadFromJsonAsync<SessionOptions>();
        if(initialOptions!=new SessionOptions())throw new Exception("Default session policy");
        var replacement=new SessionOptions(3,1,false,true,true);
        Interlocked.Add(ref tick,61000);
        if ((await client.PostAsJsonAsync("/save-session-options",new {current="wrong",options=replacement})).StatusCode!=HttpStatusCode.BadRequest ||
            (await client.PostAsJsonAsync("/save-session-options",new {current="new-password",options=new SessionOptions(99,1)})).StatusCode!=HttpStatusCode.BadRequest ||
            savedOptions!=null)throw new Exception("Invalid session policy saved");
        (await client.PostAsJsonAsync("/save-session-options",new {current="new-password",options=replacement})).EnsureSuccessStatusCode();
        if(savedOptions!=replacement || (await client.PostAsJsonAsync("/api",query)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Policy change must persist and revoke sessions");
        client.DefaultRequestHeaders.Authorization=new("Bearer",await SignIn("admin","new-password"));
        var updated=await (await client.PostAsJsonAsync("/session-options",query)).Content.ReadFromJsonAsync<SessionOptions>();
        if(updated!=replacement)throw new Exception("Wrong session settings after login");
        Interlocked.Add(ref tick,180000);
        if((await client.PostAsJsonAsync("/api",query)).StatusCode!=HttpStatusCode.Unauthorized)
            throw new Exception("Updated idle timeout ignored");
        client.DefaultRequestHeaders.Authorization=new("Bearer",await SignIn("admin","new-password"));
        Console.WriteLine("Session policy update, reauthentication, invalidation and new idle timeout passed");
        var beforeDelay=actions;
        if ((await client.PostAsJsonAsync("/api",new { action="delayed" })).StatusCode!=HttpStatusCode.Unauthorized || actions!=beforeDelay)
            throw new Exception("Queued command ran after idle expiry");
        Console.WriteLine("Admin, operator, viewer, client authorization and dispatch expiry passed");
        Interlocked.Add(ref tick,61000);
        expireWhileQueued=true;
        var priorAccounts=storedAccounts;
        client.DefaultRequestHeaders.Authorization=new("Bearer",await SignIn("admin","new-password"));
        if ((await client.PostAsJsonAsync("/users",new AccountEdit("expired","Viewer",true,"test-pass"))).StatusCode!=HttpStatusCode.Unauthorized ||
            storedAccounts!=priorAccounts) throw new Exception("Expired account write");
        client.DefaultRequestHeaders.Authorization=new("Bearer",await SignIn("admin","new-password"));
        var previousCredential=saved;
        if ((await client.PostAsJsonAsync("/password",new { current="new-password",next="expired-password" })).StatusCode!=HttpStatusCode.Unauthorized ||
            previousCredential!=saved) throw new Exception("Expired password write");
        expireWhileQueued=false;
        var reloaded = new DashboardAccounts(JsonSerializer.Deserialize<HotspotManager.Engine.DashboardAccount[]>(storedAccounts),
            (_,validate)=>Task.CompletedTask,_=>Task.FromResult(true));
        if(reloaded.Find("operator") is not {Enabled:false, Role:"Operator",LastLogin:not null})
            throw new Exception("Account reload");
        Console.WriteLine("Account conflict, saved permission reload and queued credential expiry passed");
        Interlocked.Add(ref tick,61000);
        for (int i=0;i<8;i++)
            if ((await client.PostAsJsonAsync("/login",new {username="unknown",password="new-password"})).StatusCode!=HttpStatusCode.Unauthorized)
                throw new Exception("Login rejection");
        if ((await client.PostAsJsonAsync("/login",login)).StatusCode!=HttpStatusCode.TooManyRequests)
            throw new Exception("Rate limit");
        Console.WriteLine("Local HTTPS, credential, origin and logout checks passed");
        await RestartChecks.Run(loopback);
    }
}
