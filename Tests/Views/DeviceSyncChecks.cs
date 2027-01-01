using System.Reflection;
using System.Text.Json;
using System.Windows.Threading;
using HotspotManager;
using HotspotManager.Services;

internal static class DeviceSyncChecks
{
    // Exercise the production dispatcher and temporary SQLite fixture, without starting a listener or sharing.
    internal static void Run(MainWindow window, MainWindow.BackupEntry saved)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var action = typeof(MainWindow).GetMethod("DashboardAction", flags);
        var discovery = typeof(MainWindow).GetNestedType("DiscoveredClient", BindingFlags.NonPublic);
        typeof(MainWindow).GetMethod("LoadManagementDeviceRows",flags).Invoke(window,[Array.CreateInstance(discovery,0)]);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonElement Request(WebCommand command)
        {
            var task = window.Dispatcher.InvokeAsync(() => (Task<object>)action.Invoke(window,[command])).Task.Unwrap();
            return Pump(task);
        }
        JsonElement Pump(Task<object> task)
        {
            var frame = new DispatcherFrame();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var registration = timeout.Token.Register(() => frame.Continue=false);
            task.GetAwaiter().OnCompleted(() => frame.Continue=false);
            Dispatcher.PushFrame(frame);
            if (!task.IsCompleted) throw new TimeoutException("Device sync dispatch");
            return JsonSerializer.SerializeToElement(task.GetAwaiter().GetResult(),options);
        }
        JsonElement Client(JsonElement message) => message.GetProperty("clients").EnumerateArray()
            .Single(c => c.GetProperty("mac").GetString()==saved.Mac);
        // Simulate all resolver slots being occupied. No DNS call may escape the queue.
        var slots=(SemaphoreSlim)typeof(MainWindow).GetField("_websiteDnsSlots",flags).GetValue(window);
        var lifetime=new CancellationTokenSource();
        typeof(MainWindow).GetField("_observerLifetime",flags).SetValue(window,lifetime);
        int held=0;
        try {
            while(slots.Wait(0)) held++;
            var queued=(Task)typeof(MainWindow).GetMethod("ResolveWebsiteHostAsync",flags)
                .Invoke(window,["fixture.invalid",lifetime.Token]);
            typeof(MainWindow).GetMethod("StopWebsiteObservers",flags).Invoke(window,null);
            var frame=new DispatcherFrame();
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var registration=timeout.Token.Register(()=>frame.Continue=false);
            queued.GetAwaiter().OnCompleted(()=>frame.Continue=false);
            Dispatcher.PushFrame(frame);
            if (!queued.IsCanceled || slots.CurrentCount!=0) throw new Exception("DNS observer cancellation");
        } finally { if (held>0) slots.Release(held); }
        var checkHealth=Request(new("health"));
        if(checkHealth.GetProperty("handles").GetInt32()<1 || checkHealth.GetProperty("memoryMiB").GetDouble()<=0 ||
           !checkHealth.GetProperty("storage").GetString().StartsWith("ok") || checkHealth.TryGetProperty("error",out _))
            throw new Exception("Sanitized process health sample");
        var output = (System.Windows.Controls.ComboBox)window.FindName("OutputModeCombo");
        var previousMode=output.SelectedIndex;
        output.SelectedIndex=0;
        var sessionBox=(System.Windows.Controls.TextBox)window.FindName("TotalQuotaBox");
        var passBox=(System.Windows.Controls.PasswordBox)window.FindName("PasswordBox");
        var status=Request(new("state"));
        var grant=(System.Windows.Controls.CheckBox)window.FindName("PermitDhcp");
        var initialRoute=status.GetProperty("routeToken").GetGuid();
        if (status.GetProperty("hotspot").GetProperty("allowRepair").GetBoolean()) throw new Exception("Default DHCP grant");
        grant.IsChecked=true;
        status=Request(new("state"));
        if (!status.GetProperty("hotspot").GetProperty("allowRepair").GetBoolean() ||
            status.GetProperty("routeToken").GetGuid()==initialRoute) throw new Exception("DHCP grant reused old route");
        try {
            Request(new("repairDhcp",Preference:"repairDhcp",Consent:true,RouteToken:initialRoute));
            throw new Exception("Old DHCP request accepted");
        } catch (DashboardConflictException) { }
        grant.IsChecked=false;
        try {
            Request(new("repairDhcp",Preference:"repairDhcp",Consent:true,RouteToken:status.GetProperty("routeToken").GetGuid()));
            throw new Exception("Revoked DHCP request accepted");
        } catch (DashboardConflictException) { }
        var beforeLimit=status.GetProperty("hotspot").GetProperty("limitMb").GetDecimal();
        var editLimit=new WebCommand("wifiLimit",RouteToken:status.GetProperty("routeToken").GetGuid(),Consent:true,SessionAmount:1.25m,Unit:"GB");
        var initialText=sessionBox.Text;
        sessionBox.Text="77";
        try { Request(editLimit);throw new Exception("Desktop limit draft overwritten"); }
        catch(DashboardConflictException) { }
        sessionBox.Text=initialText;
        // Deny replacement of the synthetic fixture file while permitting ordinary reads.
        void DenyWrite(string member, WebCommand command)
        {
            var path=(string)typeof(MainWindow).GetField(member,flags).GetValue(window);
            var original=System.IO.File.ReadAllBytes(path);
            using var held=System.IO.File.Open(path,System.IO.FileMode.Open,System.IO.FileAccess.Read,System.IO.FileShare.Read);
            try { Request(command);throw new Exception("Blocked settings replacement accepted"); }
            catch(Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException) { }
            if (!System.IO.File.ReadAllBytes(path).SequenceEqual(original)) throw new Exception("Blocked write altered file");
        }
        DenyWrite("_quotaStatePath",editLimit);
        if(Request(new("state")).GetProperty("hotspot").GetProperty("limitMb").GetDecimal()!=beforeLimit ||
            sessionBox.Text!=initialText)throw new Exception("Quota rollback failure");
        var limited=Request(editLimit);
        if(limited.GetProperty("hotspot").GetProperty("limitMb").GetDecimal()!=1280)throw new Exception("Wi-Fi limit units");
        try { Request(editLimit);throw new Exception("Stale session limit"); }
        catch(DashboardConflictException) { }
        var unlimited=Request(editLimit with {RouteToken=limited.GetProperty("routeToken").GetGuid(),SessionAmount=0});
        if(unlimited.GetProperty("hotspot").GetProperty("limitMb").GetDecimal()!=0)throw new Exception("Wi-Fi unlimited");
        var restoredWifi=Request(editLimit with { RouteToken=unlimited.GetProperty("routeToken").GetGuid(),SessionAmount=beforeLimit,Unit="MB" });
        var change=new WebCommand("wifiCredentials",RouteToken:restoredWifi.GetProperty("routeToken").GetGuid(),Consent:true,
            Ssid:"Test Wi-Fi",Passphrase:"fixture-wifi-67");
        typeof(MainWindow).GetField("_wifiDraft",flags).SetValue(window,false);
        var priorPassword=passBox.Password;
        DenyWrite("_engineSettingsPath",change);
        if (priorPassword!=passBox.Password || Request(new("state")).GetProperty("routeToken").GetGuid()!=change.RouteToken)
            throw new Exception("Credential rollback changed current route");
        var resultWifi=Request(change);
        if(passBox.Password!=change.Passphrase || resultWifi.GetRawText().Contains(change.Passphrase) ||
            resultWifi.GetProperty("hotspot").GetProperty("name").GetString()!=change.Ssid)
            throw new Exception("Wi-Fi save or password leak");
        passBox.Password="local-draft";
        try { Request(change with {RouteToken=Request(new("state")).GetProperty("routeToken").GetGuid()});throw new Exception("Password draft overwritten"); }
        catch(DashboardConflictException) { }
        output.SelectedIndex=1;
        try { Request(editLimit with {RouteToken=Request(new("state")).GetProperty("routeToken").GetGuid()});throw new Exception("Ethernet limit accepted"); }
        catch(DashboardConflictException) { }
        output.SelectedIndex=previousMode;
        try { MainWindow.ValidateNetwork(new string('ش',17),"fixture-wifi-67");throw new Exception("Overlong SSID"); }
        catch(ArgumentException) { }
        Console.WriteLine("Hotspot credentials, draft protection, Wi-Fi quota and Ethernet exclusion passed");
        var stored = typeof(MainWindow).GetField("_quotaState",flags).GetValue(window);
        var units = (Dictionary<string,string>)stored.GetType().GetProperty("DeviceQuotaUnits").GetValue(stored);
        units.Remove(saved.Mac);
        var legacy=Client(Request(new("state",DevicesOnly:true)));
        if (legacy.GetProperty("unit").GetString()!="GB") throw new Exception("Unitless legacy quota changed magnitude");
        units[saved.Mac]=saved.Unit;
        var packet=Request(new("state",DevicesOnly:true));
        if (packet.TryGetProperty("visits",out _) || packet.TryGetProperty("usage",out _) ||
            packet.TryGetProperty("global",out _)) throw new Exception("Reports in fast device state");
        var noLimit=packet.GetProperty("clients").EnumerateArray().Single(c=>c.GetProperty("mac").GetString()=="02:00:00:00:10:02");
        if (noLimit.GetProperty("amount").GetDecimal()!=0 || noLimit.GetProperty("unit").GetString()!="GB" ||
            noLimit.GetProperty("period").GetString()!="Monthly" || noLimit.GetProperty("quotaPercent").ValueKind!=JsonValueKind.Null)
            throw new Exception("A new editor must suggest monthly GB without installing a quota");
        if (Client(packet).GetProperty("unit").GetString()!="MB" || Client(packet).GetProperty("amount").GetDecimal()!=saved.Quota)
            throw new Exception("Existing device quota defaults changed");
        var token=Client(packet).GetProperty("deviceToken").GetGuid();
        var limit=Client(Request(new("limits",saved.Mac,Down:"12",Up:"4",DeviceToken:token)));
        if(limit.GetProperty("down").GetDouble()!=12 || limit.GetProperty("up").GetDouble()!=4)
            throw new Exception("Live speed edit");
        try
        {
            Request(new("quota",saved.Mac,Period:"Daily",Value:1,Unit:"MB",DeviceToken:token));
            throw new Exception("Stale dashboard write accepted");
        }
        catch (DashboardConflictException) { }
        var quota=Client(Request(new("quota",saved.Mac,Period:"Monthly",Value:2,Unit:"GB",
            DeviceToken:limit.GetProperty("deviceToken").GetGuid())));
        if (quota.GetProperty("amount").GetDecimal()!=2 || quota.GetProperty("unit").GetString()!="GB" ||
            quota.GetProperty("period").GetString()!="Monthly") throw new Exception("Live quota edit");
        var renamed=Client(Request(new("rename",saved.Mac,Alias:"Updated",DeviceToken:quota.GetProperty("deviceToken").GetGuid())));
        Request(new("resetSession",saved.Mac,DeviceToken:renamed.GetProperty("deviceToken").GetGuid()));
        var restored=window.CreateDeviceBackup().Devices.Single(d=>d.Mac==saved.Mac);
        if (restored.Alias!="Updated" || restored.DownloadMbps!=12 || restored.UploadMbps!=4 ||
            restored.Quota!=2 || restored.Unit!="GB" || restored.Monthly!=saved.Monthly || restored.Used!=saved.Used ||
            restored.Allowed!=saved.Allowed) throw new Exception("Dashboard mutations lost saved device state");
        var snapshot=Request(new("state",DevicesOnly:true));
        string PolicyRevision()=>snapshot.GetProperty("policyRevision").GetString();
        var group=new DashboardPolicyEdit(PolicyRevision(),"Web group",Members:[saved.Mac],Shared:true,
            AllowanceMb:100,ExtraMb:25.5m,RenewalDay:1,CarryOver:false);
        snapshot=Request(new("saveGroup",Policy:group));
        JsonElement CurrentGroup()=>snapshot.GetProperty("groups").EnumerateArray()
            .Single(g=>g.GetProperty("name").GetString()=="Web group");
        if(CurrentGroup().GetProperty("extraMb").GetDecimal()!=25.5m)throw new Exception("Extra allowance lost");
        var changedMonth=restored with {Monthly=1048576,Used=1048576};
        void ImportMonth(MainWindow.BackupEntry entry)
        {
            window.RestoreDeviceBackup(new(1,DateTime.Today,[entry]));
            snapshot=Request(new("state",DevicesOnly:true));
        }
        ImportMonth(changedMonth);
        if(CurrentGroup().GetProperty("percent").GetDouble()<=0.7)throw new Exception("Group missed replacement usage");
        ImportMonth(restored);
        var reset=group with {Id=CurrentGroup().GetProperty("id").GetGuid(),Revision=PolicyRevision()};
        snapshot=Request(new("resetGroup",Policy:reset));
        if(CurrentGroup().GetProperty("percent").GetDouble()!=0)throw new Exception("Group usage reset failed");
        try { Request(new("resetGroup",Policy:reset));throw new Exception("Repeated reset allowed"); }
        catch(DashboardConflictException) { }
        ImportMonth(changedMonth);
        if(CurrentGroup().GetProperty("percent").GetDouble()!=0)throw new Exception("Import undid manual group reset");
        ImportMonth(restored);
        snapshot=Request(new("deleteGroup",Policy:reset with {Revision=PolicyRevision()}));
        if(snapshot.GetProperty("groups").EnumerateArray().Any(g=>g.GetProperty("id").GetGuid()==reset.Id) ||
           window.CreateDeviceBackup().Devices.Single(d=>d.Mac==saved.Mac)!=restored)
            throw new Exception("Group deletion changed individual state");
        Console.WriteLine("Extra allowance, group reset, stale reset rejection and deletion passed");
        HostPreferences Preferences(JsonElement value) => value.GetProperty("preferences").Deserialize<HostPreferences>(options);
        var expected=Preferences(snapshot);
        var toggle=new WebCommand("preference",ExpectedPreferences:expected,Preference:"quota",PreferenceValue:!expected.Quota);
        foreach(var (field,initial,values) in new[]{
            ("desktopLanguage",expected.DesktopLanguage,new[]{"en","ar"}),
            ("desktopTheme",expected.DesktopTheme,new[]{"mint","blue","dark","redwood"})})
        {
            var appearance=new WebCommand("preference",Preference:field,ExpectedPreferences:expected,Consent:true);
            foreach(var value in values.Where(v=>v!=initial))
            {
                var edit=appearance with {Appearance=value};
                try { Request(edit with {Consent=false});throw new Exception("Missing appearance consent"); }
                catch(ArgumentException) { }
                var next=Preferences(Request(edit));
                if((field=="desktopTheme"?next.DesktopTheme:next.DesktopLanguage)!=value)throw new Exception("Appearance not applied");
                try {Request(edit);throw new Exception("Stale appearance accepted");}
                catch(DashboardConflictException) { }
                if(Preferences(Request(edit with {ExpectedPreferences=next,Appearance=initial}))!=expected)
                    throw new Exception("Appearance not restored");
            }
        }
        var toggled=Preferences(Request(toggle));
        if(toggled!=(expected with {Quota=!expected.Quota}) ||
           ((System.Windows.Controls.Primitives.ToggleButton)window.FindName("QuotaNotificationsToggle")).IsChecked!=toggled.Quota)
            throw new Exception("Desktop setting did not follow web");
        try { Request(toggle); throw new Exception("Stale notification write"); }
        catch(DashboardConflictException) { }
        var restoredPrefs=Preferences(Request(toggle with { ExpectedPreferences=toggled, PreferenceValue=expected.Quota }));
        if(restoredPrefs!=expected)throw new Exception("Preferences not restored");
        try { Request(toggle with { Preference="icons", PreferenceValue=true }); throw new Exception("Missing consent"); }
        catch(ArgumentException) { }
        foreach (var (name,old) in new[]{("startInTray",expected.StartInTray),("closeToTray",expected.CloseToTray),
            ("restoreRouting",expected.RestoreRouting),("recoverGateway",expected.RecoverGateway)})
        {
            var edit=toggle with {Preference=name,PreferenceValue=!old,Consent=true};
            var changed=Preferences(Request(edit));
            if(changed==expected || Preferences(Request(edit with {ExpectedPreferences=changed,PreferenceValue=old}))!=expected)
                throw new Exception("Host preference failed "+name);
        }
        var auto=toggle with {Preference="autoDownload",PreferenceValue=true,Consent=true};
        var autoPrefs=Preferences(Request(auto));
        if(!autoPrefs.AutoDownload||!autoPrefs.AutoCheck)throw new Exception("Auto check dependency");
        var manual=Preferences(Request(auto with {ExpectedPreferences=autoPrefs,Preference="autoCheck",PreferenceValue=false}));
        if(manual.AutoDownload||manual.AutoCheck)throw new Exception("Auto download remained enabled");
        var restoredAuto=Preferences(Request(auto with {ExpectedPreferences=manual,Preference="autoCheck",PreferenceValue=expected.AutoCheck}));
        if(expected.AutoDownload)restoredAuto=Preferences(Request(auto with {ExpectedPreferences=restoredAuto}));
        if(restoredAuto!=expected)throw new Exception("Update preference roundtrip");
        try { Request(toggle with { Preference="startOnLogon", PreferenceValue=true }); throw new Exception("Missing startup consent"); }
        catch(ArgumentException) { }
        Console.WriteLine("Host settings synchronization, icon consent and concurrent preference checks passed");
        var update=Request(new("updateStatus"));
        if(update.TryGetProperty("path",out _) || update.GetProperty("token").GetGuid()==Guid.Empty)
            throw new Exception("Update status leaked a path or missed its token");
        try {Request(new("updateControl",Preference:"download",Consent:true));throw new Exception("Stale update request");}
        catch(DashboardConflictException) { }
        var period=new WebCommand("reports",saved.Mac,Period:"requests",From:DateTime.Today,To:DateTime.Today);
        var db=(DatabaseService)typeof(MainWindow).GetField("_database",flags).GetValue(window);
        var day=new DateTime(2024,3,12);
        var start=day.ToUniversalTime();
        var sample=period with {From=day,To=day};
        db.RecordSiteVisits(Enumerable.Range(-1,1004).Select(n=>new HotspotManager.Engine.SiteVisitDetectedEventArgs(
            saved.Mac,"",$"detail{n}.example",n==1002 ? day.AddDays(1).ToUniversalTime() : start.AddSeconds(n),
            "DNS",n==1000 ? "Blocked" : "Observed")));
        var desktop=db.GetSiteVisitReports(DatabaseService.RequestRows,day,day,saved.Mac);
        var web=Request(sample).GetProperty("requests");
        if(desktop.Count!=1002 || desktop[0].Domain!="detail1001.example" || desktop[1].Outcome!="Blocked" ||
           !web.EnumerateArray().Select(row=>row.GetProperty("domain").GetString()).SequenceEqual(desktop.Select(row=>row.Domain)) ||
           Request(sample with {Period="blocked"}).GetProperty("blocked").GetArrayLength()!=1)
            throw new Exception("Request window, midnight or ordering mismatch");
        typeof(MainWindow).GetMethod("PopulateReportDeviceFilter",flags).Invoke(window,null);
        var picker=(System.Windows.Controls.ComboBox)window.FindName("ReportDeviceFilterCombo");
        picker.SelectedItem=picker.Items.OfType<System.Windows.Controls.ComboBoxItem>().Single(i=>Equals(i.Tag,saved.Mac));
        ((System.Windows.Controls.DatePicker)window.FindName("ReportFromDatePicker")).SelectedDate=day;
        ((System.Windows.Controls.DatePicker)window.FindName("ReportToDatePicker")).SelectedDate=day;
        var search=(System.Windows.Controls.TextBox)window.FindName("ReportSearchBox");
        var grid=(System.Windows.Controls.DataGrid)window.FindName("SiteVisitsReportGrid");
        foreach(var term in new[]{"DETAIL100","detail1000.example","missing.example",""})
        {
            search.Text=term;
            var expectedRows=web.EnumerateArray().Select(row=>row.GetProperty("domain").GetString())
                .Where(domain=>domain.Contains(term,StringComparison.OrdinalIgnoreCase)).ToArray();
            var exportRows=(IEnumerable<HotspotManager.Models.SiteVisitReportRow>)typeof(MainWindow)
                .GetField("_filteredSiteVisitReportRows",flags).GetValue(window);
            if(!grid.Items.Cast<HotspotManager.Models.SiteVisitReportRow>().Select(r=>r.Domain).SequenceEqual(expectedRows) ||
               !exportRows.Select(r=>r.Domain).SequenceEqual(expectedRows))
                throw new Exception("WPF display or export differs from filtered dashboard data for "+term);
        }
        using(var conn=(Microsoft.Data.Sqlite.SqliteConnection)typeof(DatabaseService).GetMethod("Open",flags).Invoke(db,null))
        using(var insert=conn.CreateCommand())
        {
            insert.CommandText="""
                WITH RECURSIVE n(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<10000)
                INSERT INTO SiteVisits(TimestampUtc,DeviceMac,Domain,Outcome)
                SELECT $date,$mac,'later'||i||'.example','Observed' FROM n;
                """;
            insert.Parameters.AddWithValue("$date",start.AddHours(2).ToString("O"));
            insert.Parameters.AddWithValue("$mac",saved.Mac);
            insert.ExecuteNonQuery();
        }
        var tabs=(System.Windows.Controls.TabControl)window.FindName("ReportsTabs");
        var priorTab=tabs.SelectedIndex;
        tabs.SelectedIndex=2;
        typeof(MainWindow).GetMethod("RefreshReportsData",flags).Invoke(window,null);
        var statuses=(System.Windows.Controls.ComboBox)window.FindName("ReportValueFilterCombo");
        statuses.SelectedItem=statuses.Items.OfType<System.Windows.Controls.ComboBoxItem>().Single(i=>Equals(i.Tag,"Blocked"));
        var oldBlock=Request(sample with {Period="blocked"}).GetProperty("blocked");
        if(grid.Items.Count!=1||oldBlock.GetArrayLength()!=1||
            ((HotspotManager.Models.SiteVisitReportRow)grid.Items[0]).Domain!=oldBlock[0].GetProperty("domain").GetString())
            throw new Exception("An older block disappeared outside the mixed request window");
        search.Text="missing.example";
        if(grid.Items.Count!=0)throw new Exception("Blocked search widened");
        db.ClearSiteVisits(saved.Mac);
        tabs.SelectedIndex=priorTab;
        typeof(MainWindow).GetMethod("ClearReportFilters_Click",flags).Invoke(window,[null,null]);
        Console.WriteLine("Desktop query and dashboard matched 1002 requests across both midnight boundaries");
        var requests=Request(period);
        if(!requests.TryGetProperty("requests",out _) || requests.TryGetProperty("events",out _))
            throw new Exception("Unrelated report rows returned");
        if(Request(period with {Period="hourly"}).GetProperty("hourly").GetArrayLength()!=24)
            throw new Exception("Incomplete hourly scope");
        var boundary=period with {Period="hourly",From=new DateTime(2024,1,1),To=new DateTime(2025,1,1)};
        var hours=Request(boundary).GetProperty("hourly");
        if (hours.GetArrayLength()!=367*24 || hours[0].GetProperty("timestamp").GetString()!="2025-01-01 23:00" ||
            hours[367*24-1].GetProperty("timestamp").GetString()!="2024-01-01 00:00")
            throw new Exception("Missing empty hours at the inclusive report boundary");
        try { Request(boundary with {To=new DateTime(2025,1,2)}); throw new Exception("Oversize date range accepted"); }
        catch (ArgumentException) { }
        Console.WriteLine("Inclusive 367-day hourly range and oversized range guard passed");
        var session=Guid.NewGuid();
        var oldDays=Request(new("state")).GetProperty("retentionDays").GetInt32();
        var testDays=oldDays==3650 ? 3649 : 3650;
        var daysInput=(System.Windows.Controls.TextBox)window.FindName("KeepDays");
        daysInput.Text=oldDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
        JsonElement Maintain(DeviceTransfer command,Action validate) => Pump(window.Dispatcher.InvokeAsync(
            ()=>window.ReviewMaintenance(command,validate)).Task.Unwrap());
        var reviewDays=Maintain(new("review",session,Scope:new("retention",Days:testDays)),()=>{});
        var ticketDays=reviewDays.GetProperty("ticket").GetGuid();
        try
        {
            Maintain(new("maintain",session,Ticket:ticketDays),()=>{
                if(!window.Dispatcher.CheckAccess()) throw new DashboardConflictException();
            });
            throw new Exception("Cancelled retention applied");
        }
        catch(DashboardConflictException) { }
        if(!daysInput.IsEnabled || Request(new("state")).GetProperty("retentionDays").GetInt32()!=oldDays)
            throw new Exception("Cancelled retention remained armed");
        Console.WriteLine("Cancelled maintenance restored prior retention settings");
        foreach(var kind in new[]{"totals","month"})
        {
            var review=window.ReviewMaintenance(new("review",session,Scope:new(kind)),()=>{}).GetAwaiter().GetResult();
            var ticket=JsonSerializer.SerializeToElement(review).GetProperty("ticket").GetGuid();
            var confirm=new DeviceTransfer("maintain",session,Ticket:ticket);
            window.ReviewMaintenance(confirm,()=>{}).GetAwaiter().GetResult();
            try { window.ReviewMaintenance(confirm,()=>{}).GetAwaiter().GetResult(); throw new Exception("Replay accepted"); }
            catch(DashboardConflictException) { }
            var after=window.CreateDeviceBackup().Devices.Single(d=>d.Mac==saved.Mac);
            if(after.Received!=0 || after.Sent!=0 || after.Allowed!=saved.Allowed ||
               after.Monthly!=(kind=="month"?0:saved.Monthly) || after.Quota!=2)
                throw new Exception("Web reset leaked into other counters or approval");
        }
        const string removeMac="02:00:00:00:02:11";
        var removal=window.ReviewMaintenance(new("review",session,Scope:new("remove",removeMac)),()=>{}).GetAwaiter().GetResult();
        var removalTicket=JsonSerializer.SerializeToElement(removal).GetProperty("ticket").GetGuid();
        window.ReviewMaintenance(new("maintain",session,Ticket:removalTicket),()=>{}).GetAwaiter().GetResult();
        var left=window.CreateDeviceBackup().Devices;
        if(left.Any(d=>d.Mac==removeMac)||!left.Any(d=>d.Mac==saved.Mac&&d.Allowed))
            throw new Exception("Selected deletion scope");
        Console.WriteLine("Desktop dashboard sync, conflict and monthly usage after session reset passed");
        ResourceChecks.Sample(Request,saved.Mac);
    }
}
