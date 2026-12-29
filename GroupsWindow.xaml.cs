using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;
using System.Windows;
using System.Windows.Controls;
using CheckBox = System.Windows.Controls.CheckBox;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace HotspotManager;

public partial class GroupsWindow : Window
{
    private static string L(string en,string ar) => UiLanguage.Current.Arabic ? ar : en;
    private const long Mb=1024*1024;
    private readonly Func<GroupPolicies> _read;
    private readonly Func<IEnumerable<DeviceRow>> _devices;
    private readonly Action<Action<GroupPolicies>> _write;
    private Guid _id;
    private bool _loading;
    private DateTime _loadedCycle;
    private readonly System.Windows.Threading.DispatcherTimer _timer=new() { Interval=TimeSpan.FromSeconds(2) };

    internal GroupsWindow(Func<GroupPolicies> read,Func<IEnumerable<DeviceRow>> devices,Action<Action<GroupPolicies>> write)
    {
        _read=read;_devices=devices;_write=write;
        InitializeComponent();
        FlowDirection=UiLanguage.Current.Direction;
        SourceInitialized+=(_,_)=>WindowTitleBarTheme.Apply(this);
        Title=Heading.Text=L("Profiles & groups","الباقات والمجموعات");
        Search.ToolTip=L("Search groups","بحث في المجموعات");
        NewGroup.Content=L("+ New group","مجموعة جديدة +");
        GroupLabel.Text=L("Group name","اسم المجموعة");
        ProfileLabel.Text=L("Speed profile · the lower limit applies","باقة السرعة · يُطبّق الحد الأقل");
        EditProfiles.Content=L("Manage profiles","إدارة الباقات");
        Shared.Content=L("Enforce a shared monthly allowance","تفعيل كوتة شهرية مشتركة");
        QuotaLabel.Text=L("Allowance (MB)","الكوتة (MB)");
        ExtraLabel.Text=L("Extra this cycle (MB)","إضافي لهذه الدورة (MB)");
        DayLabel.Text=L("Renewal day (1–31)","يوم التجديد (١–٣١)");
        Carry.Content=L("Carry unused base allowance for one cycle","ترحيل المتبقي من الكوتة الأساسية لدورة واحدة");
        MemberLabel.Text=L("Find members by name, IP or MAC","ابحث بالاسم أو عنوان IP أو MAC");
        Notice.Text=L("Selecting a member moves it from its previous group. Only future usage moves. Individual blocks and quotas still apply.",
            "اختيار جهاز ينقله من مجموعته السابقة دون نقل استهلاكه السابق. يظل الحظر الفردي والكوتة الفردية ساريين.");
        Save.Content=L("Save group","حفظ المجموعة");
        ResetUsage.Content=L("Reset usage","تصفير الاستهلاك");
        Delete.Content=L("Delete group","حذف المجموعة");
        Reload(_read().Groups.FirstOrDefault()?.Id);
        _timer.Tick+=(_,_)=>RefreshUsage();
        Loaded+=(_,_)=>_timer.Start();
        Closed+=(_,_)=>_timer.Stop();
    }

    private void RefreshUsage()
    {
        var g=_read().Groups.Find(g=>g.Id==_id);
        if (g==null) { Summary.Text=L("New group","مجموعة جديدة");Usage.Visibility=Visibility.Collapsed;return; }
        var online=_devices().Count(d=>d.IsOnline && g.Members.Contains(d.MacAddress,StringComparer.OrdinalIgnoreCase));
        Usage.Visibility=g.Shared ? Visibility.Visible : Visibility.Collapsed;
        Usage.Value=g.AvailableBytes>0 ? Math.Min(100,100d*g.Used/g.AvailableBytes) : 0;
        var allowance=g.Shared ? $" / {g.AvailableBytes/(double)Mb:N1}" : "";
        Summary.Text=$"{online}/{g.Members.Length} {L("online","متصل")}  ·  {g.Used/(double)Mb:N1}{allowance} MB  ·  {L("Renews","التجديد")} {g.Renewal(DateTime.Today):d}";
    }

    internal void SelectSearchResult(Guid? group,Guid? profile)
    {
        Reload(group);
        if(profile.HasValue) LoadProfiles(profile);
    }

    private void Reload(Guid? selected)
    {
        _loading=true;
        Groups.ItemsSource=_read().Groups.OrderBy(g=>g.Name).ToArray();
        Groups.SelectedItem=_read().Groups.Find(g=>g.Id==selected);
        _loading=false;
        LoadGroup(Groups.SelectedItem as DeviceGroup);
    }

    private void LoadGroup(DeviceGroup? g)
    {
        _id=g?.Id??Guid.NewGuid();
        _loadedCycle=g?.Cycle??default;
        GroupName.Text=g?.Name??"";
        Day.Text=(g?.RenewalDay??1).ToString();
        Quota.Text=((g?.Allowance??0)/(decimal)Mb).ToString();
        Extra.Text=((g?.Extra??0)/(decimal)Mb).ToString();
        Shared.IsChecked=g?.Shared??false;Carry.IsChecked=g?.CarryOver??false;
        Delete.IsEnabled=ResetUsage.IsEnabled=g!=null;
        LoadProfiles(g?.ProfileId);
        Members.Children.Clear();
        foreach(var d in _devices().OrderBy(d=>d.IsUnknown).ThenBy(d=>d.DeviceType))
        {
            var owner=_read().For(d.MacAddress);
            Members.Children.Add(new CheckBox { Tag=d.MacAddress, IsChecked=owner?.Id==_id,
                Content=$"{d.DeviceType}   ·   {d.IpAddress}   ·   {d.MacAddress}   {owner?.Name}" });
        }
        MemberSearch.Clear();
        RefreshUsage();
    }

    private void LoadProfiles(Guid? selected)
    {
        Profiles.ItemsSource=_read().Profiles.OrderBy(p=>p.Name).Prepend(new BandwidthProfile(Guid.Empty,L("No profile","بدون باقة"),0,0)).ToArray();
        Profiles.SelectedValuePath="Id";
        Profiles.SelectedValue=selected??Guid.Empty;
    }
    private void Filter(object sender,TextChangedEventArgs e)
    {
        if (Groups==null || Members==null) return;
        if (sender==Search) Groups.Items.Filter=o=>((DeviceGroup)o).Name.Contains(Search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase);
        else foreach(CheckBox c in Members.Children) c.Visibility=c.Content.ToString()!.Contains(MemberSearch.Text.Trim(),StringComparison.OrdinalIgnoreCase)?Visibility.Visible:Visibility.Collapsed;
    }
    private void SelectGroup(object sender,SelectionChangedEventArgs e)
    {
        if (!_loading && Groups.SelectedItem is DeviceGroup g) LoadGroup(g);
    }
    private void New_Click(object sender,RoutedEventArgs e) { Search.Clear();Reload(null);GroupName.Focus(); }
    private bool Confirm(string en,string ar) => ThemedMessageDialog.Show(L(en,ar),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    private bool Commit(Action<GroupPolicies> edit)
    {
        try { _write(edit);return true; }
        catch(Exception error)
        {
            var message=error is ArgumentException ? L("Use a unique name, a valid speed and a positive shared allowance. Renewal day must be 1–31.",
                "اختر اسمًا فريدًا وسرعة صالحة وحصة مشتركة موجبة. يجب أن يكون يوم التجديد بين ١ و٣١.") : error.Message;
            ThemedMessageDialog.Show(L("Cannot save changes. ","تعذّر حفظ التغييرات. ")+message,Title,MessageBoxButton.OK,MessageBoxImage.Warning);
            return false;
        }
    }

    private void Save_Click(object sender,RoutedEventArgs e)
    {
        var members=Members.Children.OfType<CheckBox>().Where(c=>c.IsChecked==true).Select(c=>(string)c.Tag).ToArray();
        if (members.Any(m=>_read().For(m) is { } owner && owner.Id!=_id) &&
            !Confirm("Move the selected devices into this group?","نقل الأجهزة المحددة لهذه المجموعة؟")) return;
        var profile=Profiles.SelectedItem as BandwidthProfile;
        if (Commit(p=>{
            if (_loadedCycle!=default && p.Groups.Find(g=>g.Id==_id)?.Cycle!=_loadedCycle)
                throw new InvalidOperationException(L("Cycle changed. Reopen the group.","بدأت دورة جديدة. أعد فتح المجموعة."));
            static long Bytes(string text)
            {
                if (!decimal.TryParse(text,out var value) || value<0 || value>long.MaxValue/(decimal)Mb) throw new ArgumentException(L("Invalid allowance","كوتة غير صالحة"));
                return (long)(value*Mb);
            }
            p.SaveGroup(_id,GroupName.Text,members,profile?.Id==Guid.Empty?null:profile?.Id,Shared.IsChecked==true,Bytes(Quota.Text),
                int.TryParse(Day.Text,out var day)?day:0,Carry.IsChecked==true,DateTime.Today);
            var i=p.Groups.FindIndex(g=>g.Id==_id);
            p.Groups[i]=p.Groups[i] with { Extra=Bytes(Extra.Text) };
        })) { Search.Clear();Reload(_id); }
    }
    private void Reset_Click(object sender,RoutedEventArgs e)
    {
        if (Confirm("Reset shared usage only?","تصفير استهلاك المجموعة فقط؟") && Commit(p=>{
            int i=p.Groups.FindIndex(g=>g.Id==_id);
            p.Groups[i]=p.Groups[i] with { Used=0 };
        })) RefreshUsage();
    }
    private void Delete_Click(object sender,RoutedEventArgs e)
    {
        if (Confirm("Delete this group and its limits? Devices will keep their own settings.","حذف المجموعة وحدودها مع الاحتفاظ بإعدادات الأجهزة الفردية؟") &&
            Commit(p=>p.Groups.RemoveAll(g=>g.Id==_id))) Reload(null);
    }
    private void Profile_Click(object sender,RoutedEventArgs e)
    {
        var selected=(Profiles.SelectedItem as BandwidthProfile)?.Id;
        var picker=new ComboBox { ItemsSource=_read().Profiles.Prepend(new BandwidthProfile(Guid.Empty,L("+ New profile","باقة جديدة +"),0,0)).ToArray(),
            DisplayMemberPath="Name",SelectedValuePath="Id",Padding=new Thickness(8) };
        var panel=new System.Windows.Controls.StackPanel { Margin=new Thickness(20) };
        panel.Children.Add(picker);
        TextBox Field(string label)
        {
            panel.Children.Add(new System.Windows.Controls.TextBlock { Text=label,Margin=new Thickness(0,12,0,4) });
            var box=new TextBox { Padding=new Thickness(7), Background=ThemeService.Brush("PanelBrush"), Foreground=ThemeService.Brush("TextBrush") };
            panel.Children.Add(box);return box;
        }
        var name=Field(L("Profile name","اسم الباقة"));
        var down=Field(L("Download Mbps · 0 for unlimited","التنزيل بالميجابت · صفر بلا حد"));
        var up=Field(L("Upload Mbps · 0 for unlimited","الرفع بالميجابت · صفر بلا حد"));
        var window=new Window { Owner=this,Title=EditProfiles.Content.ToString(),Background=Background,Foreground=Foreground,FlowDirection=FlowDirection,
            Width=420,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel };
        var save=new Button { Content=L("Save profile","حفظ الباقة"),Padding=new Thickness(10),Margin=new Thickness(0,12,0,6) };
        var remove=new Button { Content=L("Delete unused profile","حذف باقة غير مستخدمة"),Padding=new Thickness(10) };
        panel.Children.Add(save);panel.Children.Add(remove);
        picker.SelectionChanged+=(_,_)=>{
            if (picker.SelectedItem is not BandwidthProfile p) return;
            name.Text=p.Id==Guid.Empty?"":p.Name;down.Text=p.Down.ToString();up.Text=p.Up.ToString();
            remove.IsEnabled=p.Id!=Guid.Empty && !_read().Groups.Any(g=>g.ProfileId==p.Id);
        };
        picker.SelectedValue=selected??Guid.Empty;
        save.Click+=(_,_)=>{
            if (picker.SelectedItem is not BandwidthProfile old) return;
            if (_read().Groups.Any(g=>g.ProfileId==old.Id) && !Confirm("Apply new speeds to all groups using this profile?","تطبيق السرعات الجديدة على كل المجموعات المرتبطة؟")) return;
            var id=old.Id==Guid.Empty?Guid.NewGuid():old.Id;
            if (Commit(p=>{
                if (!NetworkPolicy.TryRate(down.Text,out var d) || !NetworkPolicy.TryRate(up.Text,out var u)) throw new ArgumentException(L("Invalid speed","سرعة غير صالحة"));
                p.SaveProfile(new(id,name.Text.Trim(),(double)d,(double)u));
            })) { LoadProfiles(id);window.Close(); }
        };
        remove.Click+=(_,_)=>{
            if (picker.SelectedItem is BandwidthProfile old && Confirm("Delete this profile?","حذف الباقة؟") &&
                Commit(p=>p.Profiles.RemoveAll(x=>x.Id==old.Id && !p.Groups.Any(g=>g.ProfileId==x.Id)))) { LoadProfiles(null);window.Close(); }
        };
        window.ShowDialog();
    }
}
