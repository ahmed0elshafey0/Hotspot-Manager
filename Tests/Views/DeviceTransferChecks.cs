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
        if(profile.Options.WebAccounts.Length!=0 || profile.Options.WebAddress!=null ||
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
