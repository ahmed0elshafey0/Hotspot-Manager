using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;

namespace HotspotManager;

internal sealed record MeterReading(bool Active,bool Meter,bool? Internet,string? Source,string? Target,string SourceName,
    double Down,double Up,int Clients,(string Name,long Bytes)[] Top,string[] Conflicts,double LanMbps=0,string LanTotal="0 MB");

public partial class MonitorWindow : Window
{
    private readonly Func<MeterReading> _read;
    private readonly Func<List<EventReportRow>> _history;
    private readonly Action<string,string> _record;
    private readonly System.Windows.Threading.DispatcherTimer _timer=new() { Interval=TimeSpan.FromSeconds(2) };
    private readonly List<long?> _ping=[];
    private readonly CancellationTokenSource _stop=new();
    private readonly CancellationToken _stopped;
    private readonly Process _process=Process.GetCurrentProcess();
    private TimeSpan _cpu;
    private long _lastTick, _nextInventory, _nextProbe, _activeSince, _onlineSince;
    private bool _busy, _probing;
    private int _generation;
    private double? _dns;
    private bool? _gateway;
    private int? _tcp;
    private string _safeReport="";
    private List<InterfaceInventory> _adapters=[];
    private (DateTime At,string Source,NetworkCondition Condition)? _outage;
    private static string L(string en,string ar)=>UiLanguage.Current.Arabic?ar:en;

    private readonly Func<LogicalNetwork>? _network;
    private void OpenMap_Click(object sender,RoutedEventArgs e)
    {
        if (_network!=null) new TopologyWindow(_network) { Owner=this }.ShowDialog();
    }

    internal MonitorWindow(Func<MeterReading> read,Func<List<EventReportRow>> history,Action<string,string> record,Func<LogicalNetwork>? network=null)
    {
        _read=read;_history=history;_record=record;
        _stopped=_stop.Token;
        InitializeComponent();
        FlowDirection=UiLanguage.Current.Direction;
        Title=TitleText.Text=L("Network monitor","مراقبة الشبكة");
        InterfaceTitle.Text=L("Interfaces","المحوّلات");
        RankingTitle.Text=L("Top usage this month","الأعلى استهلاكًا هذا الشهر");
        HistoryTitle.Text=L("Recent IP changes and outages","تغيّر العناوين والانقطاعات الأخيرة");
        _network=network;
        OpenMap.Visibility=network==null?Visibility.Collapsed:Visibility.Visible;
        OpenMap.Content=L("Network map","خريطة الشبكة");
        Export.Content=L("Export diagnostics","تصدير التشخيص");
        Probes.Content=L("Enable checks while this window is open","تشغيل الفحص أثناء فتح هذه النافذة");
        Explain.Text=L("Optional ICMP to 1.1.1.1 and the source gateway, plus a system DNS lookup of example.com. ICMP may be filtered and DNS may be cached.",
            "فحص اختياري عبر ICMP للعنوان 1.1.1.1 وبوابة المصدر واستعلام DNS للنطاق example.com. قد يُحجب ICMP أو تأتي نتيجة DNS من الذاكرة.");
        LatencyLabel.Text=L("Latency (ms)","زمن الاستجابة (مللي ثانية)");
        LossLabel.Text=L("Probe loss (%)","فقد حزم الاختبار (%)");
        foreach (var chart in new[]{Download,Upload,Latency,Loss,LanPlot}) chart.Values=new ObservableCollection<double>();
        ProbePlots.Visibility=Visibility.Collapsed;
        SourceInitialized+=(_,_)=>WindowTitleBarTheme.Apply(this);
        _timer.Tick+=Refresh;
        Loaded+=(_,_)=>{_lastTick=Environment.TickCount64;_cpu=_process.TotalProcessorTime;_timer.Start();Refresh(null,new());};
        Closed+=(_,_)=>{
            _timer.Stop();
            _timer.Tick-=Refresh;
            try { _stop.Cancel(); }
            finally { _stop.Dispose();_process.Dispose(); }
        };
    }
    private static void Add(Controls.Sparkline chart,double n)
    {
        var values=chart.Values!;
        values.Add(n);
        if(values.Count>60) values.RemoveAt(0);
    }

    private void SetProbes(object sender,RoutedEventArgs e)
    {
        _generation++;_ping.Clear();_dns=null;_gateway=null;_nextProbe=0;
        ProbePlots.Visibility=Probes.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        ProbeStats.Text="";Latency.Values!.Clear();Loss.Values!.Clear();
    }

    private static async Task<long?> Echo(IPAddress address,CancellationToken token)
    {
        try
        {
            using var ping=new Ping();
            var reply=await ping.SendPingAsync(address,TimeSpan.FromMilliseconds(1500),cancellationToken:token);
            return reply.Status==IPStatus.Success?reply.RoundtripTime:null;
        }
        catch (Exception ex) when (ex is PingException or System.Net.Sockets.SocketException or InvalidOperationException) {return null;}
    }

    private async Task Probe(string? gateway)
    {
        _probing=true;
        var generation=_generation;
        try
        {
            var result=await Echo(IPAddress.Parse("1.1.1.1"),_stopped);
            if (_stopped.IsCancellationRequested||generation!=_generation)return;
            bool? reachable=IPAddress.TryParse(gateway,out var ip)?await Echo(ip,_stopped)!=null:null;
            if (_stopped.IsCancellationRequested||generation!=_generation)return;
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(_stopped);
            timeout.CancelAfter(3000);
            var elapsed=Stopwatch.StartNew();
            double? dns=null;
            try { await Dns.GetHostAddressesAsync("example.com",timeout.Token);dns=elapsed.Elapsed.TotalMilliseconds; }
            catch(Exception ex) when(ex is OperationCanceledException or System.Net.Sockets.SocketException) { }
            if (_stopped.IsCancellationRequested||generation!=_generation)return;
            _dns=dns;_gateway=reachable;
            _ping.Add(result);if(_ping.Count>30)_ping.RemoveAt(0);
            var stats=NetworkHealth.Statistics(_ping);
            if(result.HasValue) Add(Latency,result.Value);
            Add(Loss,stats.Loss??0);
            string Ms(double? value)=>value.HasValue?$"{value:F1} ms":"—";
            ProbeStats.Text=$"ICMP {Ms(stats.Average)}  ·  {L("Jitter","التذبذب")} {Ms(stats.Jitter)}  ·  {L("Loss","الفقد")} {stats.Loss:F1}%  ·  DNS {Ms(dns)}  ·  n={_ping.Count}";
        }
        catch(Exception ex) { if(!_stopped.IsCancellationRequested)ProbeStats.Text=ex.Message; }
        finally { _probing=false; }
    }

    private void SelectInterface(object sender,SelectionChangedEventArgs e)
    {
        if(Interfaces.SelectedItem is not InterfaceInventory a)return;
        InterfaceDetails.Text=$"{a.Type}   ·   {a.State}   ·   {a.LinkMbps:N0} Mbps   ·   MAC {a.Mac}\nIPv4   {a.IPv4}\nIPv6   {a.IPv6}\n{L("Gateway","البوابة")}   {a.Gateway}   ·   DNS {a.Dns}   ·   DHCP {a.Dhcp}\n↓ {a.Received/1048576d:N1} MiB   ↑ {a.Sent/1048576d:N1} MiB";
    }

    private async void Refresh(object? sender,EventArgs e)
    {
        if (_busy || _stopped.IsCancellationRequested)return;
        _busy=true;
        try
        {
            var now=Environment.TickCount64;
            if(now>=_nextInventory)
            {
                _nextInventory=now+10000;
                var data=await Task.Run(()=>{
                    int? tcp=null;
                    try { tcp=IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().Count(c=>c.State==TcpState.Established); }
                    catch(NetworkInformationException) { }
                    return (Interfaces:InterfaceInventory.Read(),Events:_history(),Tcp:tcp);
                });
                if(_stopped.IsCancellationRequested)return;
                _tcp=data.Tcp;
                _adapters=data.Interfaces;
                var id=(Interfaces.SelectedItem as InterfaceInventory)?.Id??_read().Source;
                Interfaces.ItemsSource=_adapters;
                Interfaces.SelectedItem=_adapters.Find(a=>a.Id==id)??_adapters.FirstOrDefault();
                History.Text=string.Join("\n",data.Events.Where(x=>x.EventType is "IP_CHANGED" or "IP_CONFLICT" or "OUTAGE" or "RESTORED")
                    .Take(15).Select(x=>$"{x.Timestamp}  ·  {x.DeviceName}  ·  {x.Details}"));
                if(History.Text.Length==0)History.Text=L("No recent events","لا توجد أحداث حديثة");
            }
            var s=_read();
            var src=_adapters.Find(a=>a.Id==s.Source);
            bool? Up(string? id)=>string.IsNullOrEmpty(id)?null:_adapters.Any(a=>a.Id==id && a.State=="Up");
            if(Probes.IsChecked==true && !_probing && now>=_nextProbe)
            {
                _nextProbe=now+new[]{30000,60000,300000}[Math.Max(0,Interval.SelectedIndex)];
                _=Probe(src?.Gateway.Split(',')[0]);
            }
            var health=new HealthSample(s.Active,s.Meter,Up(s.Source),Up(s.Target),s.Internet,_ping.Count==0?null:_dns.HasValue,_gateway);
            var condition=health.Condition;
            var hint=condition switch {
                NetworkCondition.SourceDown=>L("Source disconnected. Check the upstream connection.","المصدر مفصول. راجع اتصال الإنترنت."),
                NetworkCondition.TargetDown=>L("Target disconnected. Check the downstream cable.","المخرج مفصول. راجع كابل الأجهزة."),
                NetworkCondition.MonitoringFailed=>L("Monitoring failed. Check Npcap and WFP.","تعذرت المراقبة. راجع Npcap وWFP."),
                NetworkCondition.GatewayUnreachable=>L("Gateway did not reply. Check the route and cable.","لم ترد البوابة. راجع المسار والكابل."),
                NetworkCondition.DnsError=>L("DNS lookup failed. Check resolver settings.","تعذّر استعلام DNS. راجع إعدادات الخادم."),
                NetworkCondition.InternetDown=>L("Windows reports no Internet. Check your source.","ويندوز لا يرصد اتصالًا بالإنترنت. راجع المصدر."),
                NetworkCondition.Online=>L("Windows reports Internet access.","ويندوز يرصد اتصالًا بالإنترنت."),
                NetworkCondition.Offline=>L("Routing is off.","التوجيه متوقف."),
                _=>L("Internet status unavailable.","حالة الإنترنت غير متاحة.")
            };
            if (!s.Active) _outage=null;
            else if (s.Internet==false && _outage==null)
            {
                _outage=(DateTime.UtcNow,s.SourceName,condition);
                _record("OUTAGE",$"{s.SourceName} · {hint}");
            }
            else if (s.Internet==true && _outage is { } failure)
            {
                _record("RESTORED",$"{failure.Source} · {L("Restored","عاد الاتصال")} · {DateTime.UtcNow-failure.At:hh\\:mm\\:ss}");
                _outage=null;
            }
            _activeSince=s.Active?(_activeSince==0?now:_activeSince):0;
            _onlineSince=s.Internet==true?(_onlineSince==0?now:_onlineSince):0;
            string Duration(long since)=>since==0?"—":TimeSpan.FromMilliseconds(Math.Max(0,now-since)).ToString(@"d\.hh\:mm\:ss");
            _process.Refresh();
            var cpu=_process.TotalProcessorTime;
            var load=(cpu-_cpu).TotalMilliseconds/Math.Max(1,now-_lastTick)/Environment.ProcessorCount;
            _cpu=cpu;_lastTick=now;
            Status.Text=$"{L("Routing","التوجيه")} {Duration(_activeSince)}   ·   {L("Internet","الإنترنت")} {Duration(_onlineSince)}   ·   {s.Clients} {L("online","متصل")}";
            Vitals.Text=$"RoutePilot CPU {Math.Clamp(load,0,1):P1}   ·   RAM {_process.WorkingSet64/1048576d:F1} MiB   ·   ↕ {s.Down+s.Up:F2} Mbps   ·   {L("Host TCP","اتصالات الكمبيوتر")} {_tcp?.ToString()??"—"}";
            HealthHint.Text=hint+" "+L("Times measured while open.","تُحسب المدد أثناء فتح النافذة.");
            Duplicates.Text=s.Conflicts.Length==0?"":L("Duplicate IP addresses: ","عناوين متكررة: ")+string.Join(", ",s.Conflicts);
            DownLabel.Text=$"WAN ↓ {L("Download","التنزيل")}   {s.Down:F2} Mbps";
            UpLabel.Text=$"WAN ↑ {L("Upload","الرفع")}   {s.Up:F2} Mbps";
            LanLabel.Text=$"LAN · {L("Observed traffic","النقل المرصود")}   {s.LanMbps:F2} Mbps   ·   {L("Session","الجلسة")} {s.LanTotal}";
            Add(LanPlot,s.LanMbps);
            Add(Download,s.Down);Add(Upload,s.Up);
            Ranking.Children.Clear();
            foreach (var device in s.Top)
            {
                Ranking.Children.Add(new TextBlock { Text=$"{device.Name}  ·  {device.Bytes/1048576d:N1} MiB" });
                Ranking.Children.Add(new System.Windows.Controls.ProgressBar { Maximum=Math.Max(1,s.Top[0].Bytes), Value=device.Bytes, Height=5,Foreground=ThemeService.Brush("AccentBrush") });
            }
            _safeReport=$"RoutePilot {DateTime.UtcNow:O}\n{condition}\n{Vitals.Text}\nDNS response measured: {_dns.HasValue}\nAdapters: {_adapters.Count}\nIP conflicts: {s.Conflicts.Length}\nClients: {s.Clients}";
        }
        catch(Exception ex){ if(!_stopped.IsCancellationRequested) HealthHint.Text=ex.Message; }
        finally { _busy=false; }
    }

    private void Export_Click(object sender,RoutedEventArgs e)
    {
        var dialog=new Microsoft.Win32.SaveFileDialog { Filter="Text (*.txt)|*.txt",FileName="RoutePilot-diagnostics.txt" };
        if(_safeReport.Length==0 || dialog.ShowDialog(this)!=true)return;
        try {File.WriteAllText(dialog.FileName,_safeReport);}
        catch(Exception ex){ HealthHint.Text=ex.Message; }
    }
}
