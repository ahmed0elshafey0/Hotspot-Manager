using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HotspotManager;
using HotspotManager.Services;

internal static class DeviceTransferChecks
{
    private static readonly MainWindow.DeviceBackup FileData = new(1, DateTime.Today,
        [new("02:00:00:00:02:11","Alias","Phone","", "", "",1,true,5,1,10,"MB","Daily",10,10,10,10,9007199254740993,1)]);
    private static readonly Guid Ticket = Guid.NewGuid();

    internal static Task<object> Handle(DeviceTransfer request,Action validate)
    {
        validate();
        if (request.Session == Guid.Empty) throw new Exception("Missing session");
        return Task.FromResult<object>(request.Operation switch
        {
            "export" => FileData,
            "preview" when request.Backup.Devices.Single()==FileData.Devices.Single() => new { ticket=Ticket },
            "apply" when request.Ticket==Ticket && request.RestoreAccess => new { imported=1 },
            _ => throw new DashboardConflictException()
        });
    }

    internal static async Task Loopback(HttpClient client)
    {
        var download=await client.PostAsJsonAsync("/devices/export",new {});
        download.EnsureSuccessStatusCode();
        var json=await download.Content.ReadAsStringAsync();
        if (download.Content.Headers.ContentDisposition?.DispositionType!="attachment" ||
            MainWindow.ReadDeviceBackup(json).Devices.Single()!=FileData.Devices.Single()) throw new Exception("Transfer format lost precision");
        Task<HttpResponseMessage> Post(string path,string text)=>client.PostAsync(path,new StringContent(text,Encoding.UTF8,"application/json"));
        var large=new string(' ',18000)+json;
        (await Post("/devices/preview",large)).EnsureSuccessStatusCode();
        if ((await Post("/api",large)).IsSuccessStatusCode ||
            (await Post("/devices/preview",json.Replace("\"Sent\":1","\"Sent\":1,\"Sent\":0"))).IsSuccessStatusCode ||
            (await Post("/devices/preview",json.Replace("\"Sent\":1","\"Skipped\":1"))).IsSuccessStatusCode)
            throw new Exception("Ambiguous backup or relaxed API limit");
        const int limit=16*1024*1024;
        var bytes=new byte[limit+1];
        bytes.AsSpan().Fill(32);
        Encoding.UTF8.GetBytes(json,bytes);
        foreach(bool chunked in new[]{false,true})
        foreach(int size in new[]{limit+1,limit})
        {
            using var request=new HttpRequestMessage(HttpMethod.Post,"/devices/preview")
                {Content=new ByteArrayContent(bytes,0,size)};
            request.Content.Headers.ContentType=new("application/json");
            request.Headers.TransferEncodingChunked=chunked;
            request.Headers.ExpectContinue=!chunked;
            using var response=await client.SendAsync(request);
            if((int)response.StatusCode!=(size>limit?413:200))
                throw new Exception($"Backup size {size}, chunked={chunked}: {response.StatusCode}");
        }
        var apply=new ImportConfirmation(Ticket,"new-password",true,true);
        if ((await client.PostAsJsonAsync("/devices/apply",apply with {Current="incorrect"})).IsSuccessStatusCode ||
            (await client.PostAsJsonAsync("/devices/apply",apply with {Confirm=false})).IsSuccessStatusCode)
            throw new Exception("Missing reauthentication or confirmation");
        (await client.PostAsJsonAsync("/devices/apply",apply)).EnsureSuccessStatusCode();
        Console.WriteLine("Device transfer HTTPS limits, format, confirmation and reauthentication passed");
    }

    internal static void Run(MainWindow window, MainWindow.BackupEntry saved)
    {
        var session=Guid.NewGuid();
        var exported=(MainWindow.Profile)window.TransferDevices(new("exportProfile",session),()=>{});
        var profile=MainWindow.ReadProfile(JsonSerializer.Serialize(exported));
        if(profile.Options.GatewayAddress!=null || profile.Options.WebAccounts.Length!=0 || profile.Options.WebAddress!=null ||
            profile.Options.ProtectedPassword!=null || profile.Options.WebCredential!=null ||
            profile.Options.InternetAdapterId!=null || profile.Options.TargetAdapterId!=null ||
            profile.Options.Ssid!="" || !profile.Backup.Devices.Contains(saved))
            throw new Exception("Private credentials or device data in profile transfer");
        try {MainWindow.ReadProfile(JsonSerializer.Serialize(exported with { TotalGb=-1 })); throw new Exception("Invalid profile accepted");}
        catch(System.IO.InvalidDataException) { }
        Guid Preview(MainWindow.DeviceBackup backup) => JsonSerializer.SerializeToElement(
            window.TransferDevices(new("preview",session,backup),()=>{})).GetProperty("ticket").GetGuid();
        void Reject(DeviceTransfer command)
        {
            try {window.TransferDevices(command,()=>{});}
            catch(DashboardConflictException){return;}
            throw new Exception("Accepted stale preview");
        }
        var cap=(System.Windows.Controls.TextBox)window.FindName("TotalQuotaBox");
        var originalCap=cap.Text;
        var settingsField=typeof(MainWindow).GetField("_engineSettings",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        HotspotManager.Engine.EngineSettings Current()=>(HotspotManager.Engine.EngineSettings)settingsField.GetValue(window);
        var local=(Current().Ssid, Current().ProtectedPassword, Current().WebCredential, Current().GatewayAddress);
        Guid PreviewProfile()
        {
            var incoming=MainWindow.ReadProfile(JsonSerializer.Serialize(exported));
            incoming.Options.Ssid="untrusted-network";
            incoming.Options.ProtectedPassword="invalid";
            incoming.Options.WebCredential="invalid";
            return JsonSerializer.SerializeToElement(window.TransferDevices(
                new("preview",session,incoming.Backup,Profile:incoming),()=>{})).GetProperty("ticket").GetGuid();
        }
        var pending=new DeviceTransfer("apply",session,Ticket:PreviewProfile());
        cap.Text="3.67";
        Reject(pending);
        if(cap.Text!="3.67")throw new Exception("Profile replaced an unsaved limit");
        cap.Text=originalCap;
        var dns=(System.Windows.Controls.TextBox)window.FindName("PrimaryDnsBox");
        var originalDns=dns.Text;
        var dnsPending=pending with {Ticket=PreviewProfile()};
        dns.Text="192.0.2.47";
        Reject(dnsPending);
        if(dns.Text!="192.0.2.47")throw new Exception("Profile replaced an unsaved DNS field");
        dns.Text=originalDns;
        var password=(System.Windows.Controls.PasswordBox)window.FindName("PasswordBox");
        var routePending=pending with {Ticket=PreviewProfile()};
        var originalPassword=password.Password;
        password.Password="draft-only";
        password.Password=originalPassword;
        Reject(routePending);
        var host=(System.Windows.Controls.ContentControl)window.FindName("GroupHost");
        var groupPending=pending with {Ticket=PreviewProfile()};
        host.Content=new GroupsEditor(()=>new(),()=>[],_=>throw new Exception("Unexpected write"));
        try { Reject(groupPending); }
        finally { host.Content=null; }
        Console.WriteLine("DNS draft, routing revision and open group editor conflicts passed");
        var show=typeof(MainWindow).GetMethod("ShowGroupEditor",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
        void Navigate(bool visible)=>show.Invoke(window,[visible]);
        foreach (var field in new[]{"GroupName","ProfileName"})
        {
            foreach (bool full in new[]{false,true})
            {
                var apply=pending with {Ticket=full ? PreviewProfile() : Preview(exported.Backup)};
                Navigate(true);
                var editor=(GroupsEditor)host.Content;
                var box=(System.Windows.Controls.TextBox)editor.FindName(field);
                var original=box.Text;
                box.Text="Detached draft";
                Navigate(false);
                Reject(apply);
                Reject(new("preview",session,exported.Backup,Profile:full ? exported : null));
                Navigate(true);
                if(host.Content!=editor || box.Text!="Detached draft") throw new Exception("Detached import lost "+field);
                box.Text=original;
                Navigate(false);
                Reject(apply);
            }
        }
        Console.WriteLine("Detached group and speed drafts survived both import paths");
        var approved=pending with {Ticket=PreviewProfile()};
        Reject(approved with {Session=Guid.NewGuid()});
        window.TransferDevices(approved,()=>{});
        Reject(approved);
        if(local!=(Current().Ssid,Current().ProtectedPassword,Current().WebCredential,Current().GatewayAddress) ||
           !window.CreateDeviceBackup().Devices.Contains(saved))
            throw new Exception("Profile changed local credentials or access");
        Console.WriteLine("Profile round trip, foreign session, draft conflict and replay passed");
        var file=FileData with { Devices=[saved with {Allowed=false},FileData.Devices.Single() with {Period="Session",Received=10,Monthly=0}] };
        var first=Preview(file);
        var command=new DeviceTransfer("apply",session,Ticket:first);
        Reject(command with {Session=Guid.NewGuid()});
        var second=Preview(file);
        Reject(command);
        var commit=command with {Ticket=second};
        window.TransferDevices(commit,()=>{});
        Reject(commit);
        var roundTrip=window.CreateDeviceBackup().Devices;
        if (!roundTrip.Contains(saved) || !roundTrip.Any(d=>d.Mac==file.Devices[1].Mac&&!d.Allowed&&d.Used==0))
            throw new Exception("Access or old session leaked from backup");
        var stale=Preview(file);
        window.RestoreDeviceBackup(file with {Devices=[saved with {Alias="Changed"}]});
        Reject(commit with {Ticket=stale});
        window.RestoreDeviceBackup(file with {Devices=[saved]});
        Console.WriteLine("Device import stale, replay, session, blocked-by-default and existing approval checks passed");
    }
}
