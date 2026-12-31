using HotspotManager.Engine;
using HotspotManager.Models;
using HotspotManager.Services;
using System.Windows;
using System.Windows.Controls;


namespace HotspotManager;

public partial class GroupsEditor : System.Windows.Controls.UserControl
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

    internal GroupsEditor(Func<GroupPolicies> read,Func<IEnumerable<DeviceRow>> devices,Action<Action<GroupPolicies>> write)
    {
        _read=read;_devices=devices;_write=write;
        InitializeComponent();
        Controls.TableRows.ResetOnLeave(Members);
        _ = new Controls.TableLayout(Members);
        FindGroups.SetOpen(true, false);
        FindMemberTool.SetOpen(true, false);
        DevicePickerBehavior.Attach(MemberSearch);
        Members.Loaded+=(_,_)=>{
            foreach(var column in Members.Columns.OfType<DataGridTextColumn>())
                column.ElementStyle=Members.TryFindResource(column.DisplayIndex is 1 or 2 ? "DeviceAddressCell":"RuleCell") as Style;
        };
        Members.Columns[4].Header=L("Actions","الإجراءات");
        FlowDirection=UiLanguage.Current.Direction;

        GroupTab.Header=L("Groups","المجموعات");
        ProfileTab.Header=L("Speed profiles","باقات السرعة");
        Heading.Text=L("Groups","المجموعات");
        NewProfile.Content=L("+ New profile","باقة جديدة +");
        ProfileHint.Text=L("Set a per-device or shared group speed. Choose the sharing mode in Groups. Enter 0 for unlimited.",
            "حدّد سرعة الباقة واختر طريقة مشاركتها في المجموعات. اكتب صفرًا لسرعة غير محدودة.");
        NameLabel.Text=L("Profile name","اسم الباقة");
        DownLabel.Text=L("↓ Download (Mbps)","↓ تنزيل (Mbps)");
        UpLabel.Text=L("↑ Upload (Mbps)","↑ رفع (Mbps)");
        SaveProfile.Content=L("Save profile","حفظ الباقة");
        DeleteProfile.Content=L("Delete profile","حذف الباقة");
        Search.ToolTip=L("Search groups","بحث في المجموعات");
        NewGroup.Content=L("+ New group","مجموعة جديدة +");
        GroupLabel.Text=L("Group name","اسم المجموعة");
        ProfileLabel.Text=L("Speed profile","باقة السرعة");
        ShareSpeed.Content=L("Share one WAN speed limit across all members","مشاركة سرعة الإنترنت بين جميع الأجهزة");
        SpeedHint.Text=L("Turn off for a separate cap per device. Lower individual limits still apply.",
            "عند إلغاء المشاركة، يحصل كل جهاز على حد مستقل. يسري الحد الفردي لو كان أقل.");
        AfterDownLabel.Text=L("After quota ↓ (Mbps)","التنزيل بعد نفاد الكوتة (Mbps)");
        AfterUpLabel.Text=L("After quota ↑ (Mbps)","الرفع بعد نفاد الكوتة (Mbps)");
        Members.Columns[0].Header=L("Device","الجهاز");
        Members.Columns[3].Header=L("Monthly","شهري");
        Members.Tag=L("Remove","إزالة");
        Shared.Content=L("Enforce a shared monthly allowance","تفعيل كوتة شهرية مشتركة");
        QuotaLabel.Text=L("Allowance (MB)","الكوتة (MB)");
        ExtraLabel.Text=L("Extra this cycle (MB)","إضافي لهذه الدورة (MB)");
        DayLabel.Text=L("Renewal day (1–31)","يوم التجديد (١–٣١)");
        Carry.Content=L("Carry unused base allowance for one cycle","ترحيل المتبقي من الكوتة الأساسية لدورة واحدة");
        MemberLabel.Text=L("Group members","أعضاء المجموعة");
        Notice.Text=L("Saving moves selected devices and includes existing WAN usage for this cycle. Individual quotas still cut off access.",
            "عند الحفظ ينتقل الجهاز مع استهلاك الإنترنت للدورة الحالية. نفاد الكوتة الفردية يقطع الإنترنت.");
        Save.Content=L("Save group","حفظ المجموعة");
        ResetUsage.Content=L("Reset usage","تصفير الاستهلاك");
        Delete.Content=L("Delete group","حذف المجموعة");
        Reload(_read().Groups.FirstOrDefault()?.Id);
        ReloadProfileList(_read().Profiles.FirstOrDefault()?.Id);
        _timer.Tick+=(_,_)=>{ SyncDevices(); RefreshUsage(); };
        Loaded+=(_,_)=>_timer.Start();
        Unloaded+=(_,_)=>_timer.Stop();
    }

    private readonly DeviceRow _usageMeter = new();
    private void RefreshUsage()
    {
        var g=_read().Groups.Find(g=>g.Id==_id);
        if (g==null) { Summary.ToolTip=null;Summary.Text=L("New group","مجموعة جديدة");Usage.Visibility=Visibility.Collapsed;return; }
        var online=_devices().Count(d=>d.IsOnline && g.Members.Contains(d.MacAddress,StringComparer.OrdinalIgnoreCase));
        Usage.Visibility=g.Shared ? Visibility.Visible : Visibility.Collapsed;
        _usageMeter.QuotaPercent=g.AvailableBytes>0 ? (int)Math.Min(100,100m*g.Used/g.AvailableBytes) : 0;
        Usage.Content=_usageMeter;
        var allowance=g.Shared ? $" / {MainWindow.FormatUsage(g.AvailableBytes)}" : "";
        Summary.ToolTip=$"{g.Used/(decimal)Mb:N1} MB"+(g.Shared?$" / {g.AvailableBytes/(decimal)Mb:N1} MB":"");
        var cycle=g.Shared ? $"{L("Renews","التجديد")} {g.Renewal(DateTime.Today):d}" : L("No shared limit","بدون حد مشترك");
        Summary.Text=$"{online}/{g.Members.Length} {L("online","متصل")}  ·  {MainWindow.FormatUsage(g.Used)}{allowance}  ·  {cycle}";
        if(g.Spent)
        {
            var profile=_read().Profiles.Find(p=>p.Id==g.ProfileId);
            double Cap(double? normal,double after)=>normal is >0 ? Math.Min(normal.Value,after) : after;
            Summary.Text+=$"  ·  {L("Reduced speed","سرعة مخفضة")} ↓ {Cap(profile?.Down,g.AfterDown)} ↑ {Cap(profile?.Up,g.AfterUp)} Mbps";
        }
    }

    private string? _suspendedRevision;
    private sealed record GroupDraft(string Name, string RenewalDay, string Allowance, string TopUp,
        bool? Shared, bool? Carry, Guid? Profile, bool? ShareSpeed, string AfterDown, string AfterUp, string Members);
    private GroupDraft? _groupBaseline;
    private (string Name,string Down,string Up) _profileBaseline;
    private Guid? _loadedProfile;
    private GroupDraft GroupFields() => new(GroupName.Text,Day.Text,Quota.Text,Extra.Text,Shared.IsChecked,
        Carry.IsChecked,SelectedProfileId,ShareSpeed.IsChecked,AfterDown.Text,AfterUp.Text,
        string.Join(",",_selected.Order(StringComparer.OrdinalIgnoreCase)));
    private (string,string,string) ProfileFields() => (ProfileName.Text,DownRate.Text,UpRate.Text);
    private bool GroupChanged => _groupBaseline!=GroupFields();
    private bool ProfileChanged => _profileBaseline!=ProfileFields();

    internal bool SuspendDraft()
    {
        if (!GroupChanged && !ProfileChanged) return false;
        _suspendedRevision??=DashboardPolicyEdit.Version(_read());
        return true;
    }

    internal void ResumeDraft()
    {
        if (_suspendedRevision==null) return;
        SyncDevices();
        RefreshUsage();
        if (_suspendedRevision==DashboardPolicyEdit.Version(_read()))
        {
            _suspendedRevision=null;
            ConflictPanel.Visibility=Visibility.Collapsed;
            EditorTabs.IsEnabled=true;
            return;
        }
        ConflictMessage.Text=L("Group settings changed. Your unsaved edits are shown for review.",
            "تغيّرت إعدادات المجموعات. تعديلاتك غير المحفوظة ظاهرة للمراجعة.");
        ReloadDraft.Content=L("Discard edits and reload","تجاهل التعديلات وإعادة التحميل");
        ConflictPanel.Visibility=Visibility.Visible;
        EditorTabs.IsEnabled=false;
    }

    private void ReloadDraft_Click(object sender,RoutedEventArgs e)
    {
        if (!ConfirmDiscard()) return;
        _suspendedRevision=null;
        ConflictPanel.Visibility=Visibility.Collapsed;
        EditorTabs.IsEnabled=true;
        Search.Clear();
        Reload(_id);
        ReloadProfileList(_loadedProfile);
    }

    private bool ConfirmDiscard() => Confirm("Discard unsaved edits in this editor?","تجاهل التعديلات غير المحفوظة في هذا المحرر؟");

    internal void SelectSearchResult(Guid? group,Guid? profile)
    {
        if (_suspendedRevision!=null) return;
        EditorTabs.SelectedIndex=profile.HasValue ? 1 : 0;
        if (profile.HasValue ? ProfileChanged : GroupChanged)
        {
            if (profile.HasValue ? profile==_loadedProfile : group==null || group==_id) return;
            if (!ConfirmDiscard()) return;
        }
        if (profile.HasValue) ReloadProfileList(profile);
        else { Search.Clear(); Reload(group); }
    }

    private void Reload(Guid? selected)
    {
        _loading=true;
        Groups.ItemsSource=_read().Groups.OrderBy(g=>g.Name).ToArray();
        Groups.SelectedItem=Groups.Items.OfType<DeviceGroup>().FirstOrDefault(g=>g.Id==selected);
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
        RefreshProfileUse();
        ShareSpeed.IsChecked=g?.ShareSpeed??false;
        AfterDown.Text=(g?.AfterDown??1).ToString();
        AfterUp.Text=(g?.AfterUp??0.5).ToString();
        _selected=new(g?.Members??[],StringComparer.OrdinalIgnoreCase);
        RefreshMembers();
        RefreshUsage();
        _groupBaseline=GroupFields();
    }

    private HashSet<string> _selected=new(StringComparer.OrdinalIgnoreCase);
    private DeviceRow[] _lastDevices=[];
    internal void SyncDevices()
    {
        // Ordinary usage updates arrive on the same rows. Do not rebuild the
        // picker or take focus away from a user's search on every timer tick.
        if (_lastDevices.SequenceEqual(_devices())) return;
        RefreshMembers(preserveSearch:true);
    }

    private void RefreshMembers(bool preserveSearch=false)
    {
        _lastDevices=_devices().ToArray();
        var devices=_lastDevices.OrderBy(d=>d.IsUnknown).ThenBy(d=>d.DeviceType).ToArray();
        var rows=devices.Where(d=>_selected.Contains(d.MacAddress)).ToList();
        var missing=_selected.Except(rows.Select(d=>d.MacAddress),StringComparer.OrdinalIgnoreCase).ToArray();
        foreach(var mac in missing)
            rows.Add(new DeviceRow { DeviceType=L("Unavailable device","جهاز غير متاح"), MacAddress=mac,
                IpAddress="—", MonthlyUsageText="—" });
        Save.IsEnabled=missing.Length==0;
        Save.ToolTip=missing.Length==0 ? null : L("Remove unavailable devices or wait for them to return.",
            "احذف الأجهزة غير المتاحة من الاختيار أو انتظر رجوعها.");
        Controls.TableRows.Replace(Members,rows);
        ApplyMemberFilter();
        var query=preserveSearch ? MemberSearch.Text : "";
        MemberSearch.SelectedIndex=-1;
        MemberSearch.ItemsSource=devices.Where(d=>!_selected.Contains(d.MacAddress)).ToArray();
        MemberSearch.Text=query;
        MemberSearch.Items.Filter=o=>((DeviceRow)o).MatchesSearch(query.Trim());
    }
    private void FilterMembers(object sender, TextChangedEventArgs e) => ApplyMemberFilter();

    private void ApplyMemberFilter()
    {
        if (Members?.ItemsSource == null) return;
        var search = MemberFilter.Text.Trim();
        Members.Items.Filter = search.Length == 0 ? null : item => ((DeviceRow)item).MatchesSearch(search);
    }

    private void MemberQuery(object sender,TextChangedEventArgs e)
    {
        if(MemberSearch?.SelectedItem!=null || e.OriginalSource is not System.Windows.Controls.TextBox box ||
           MemberSearch?.ItemsSource==null) return;
        var term=box.Text.Trim();
        MemberSearch.Items.Filter=o=>((DeviceRow)o).MatchesSearch(term);
        if(term.Length>0 && MemberSearch.IsKeyboardFocusWithin) MemberSearch.IsDropDownOpen=true;
    }
    private void AddMember(object sender,SelectionChangedEventArgs e)
    {
        if(MemberSearch?.SelectedItem is DeviceRow device && _selected.Add(device.MacAddress)) RefreshMembers();
    }
    private void RemoveMember(object sender,RoutedEventArgs e)
    {
        if(sender is FrameworkElement { DataContext:DeviceRow device } && _selected.Remove(device.MacAddress)) RefreshMembers();
    }

    private sealed record ProfileChoice(Guid Id, string Label)
    {
        public override string ToString() => Label;
    }

    private IEnumerable<ProfileChoice> Choices()
    {
        static string Rate(double value) => value==0 ? "∞" : value.ToString("G");
        return _read().Profiles.OrderBy(p=>p.Name)
            .Select(p=>new ProfileChoice(p.Id,$"{p.Name}  ·  ↓ {Rate(p.Down)}   ↑ {Rate(p.Up)} Mbps"));
    }

    private Guid? SelectedProfileId => Profiles.SelectedItem is ProfileChoice choice && choice.Id!=Guid.Empty ? choice.Id : null;

    private void LoadProfiles(Guid? selected)
    {
        Profiles.ItemsSource=Choices().Prepend(new ProfileChoice(Guid.Empty,L("No profile","بدون باقة"))).ToArray();
        Profiles.SelectedValue=selected??Guid.Empty;
        if (Profiles.SelectedIndex<0) Profiles.SelectedIndex=0;
    }

    private void Filter(object sender,TextChangedEventArgs e)
    {
        if (Groups==null || Members==null) return;
        if (sender==Search) Groups.Items.Filter=o=>((DeviceGroup)o).Name.Contains(Search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase);
    }
    private void SelectGroup(object sender,SelectionChangedEventArgs e)
    {
        if (_loading || Groups.SelectedItem is not DeviceGroup g || g.Id==_id) return;
        if (GroupChanged && !ConfirmDiscard())
        {
            _loading=true;
            Groups.SelectedItem=Groups.Items.OfType<DeviceGroup>().FirstOrDefault(item=>item.Id==_id);
            _loading=false;
            return;
        }
        LoadGroup(g);
    }
    private void New_Click(object sender,RoutedEventArgs e) { if (GroupChanged && !ConfirmDiscard()) return; Search.Clear();Reload(null);GroupName.Focus(); }
    private bool Confirm(string en,string ar) => ThemedMessageDialog.Show(L(en,ar),((TabItem)EditorTabs.SelectedItem).Header.ToString()!,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    private bool Commit(Action<GroupPolicies> edit)
    {
        if (_suspendedRevision!=null) return false;
        try { _write(edit);return true; }
        catch(Exception error)
        {
            var message=error is ArgumentException ? L("Use a unique name, a valid speed and a positive shared allowance. Renewal day must be 1–31.",
                "اختر اسمًا فريدًا وسرعة صالحة وحصة مشتركة موجبة. يجب أن يكون يوم التجديد بين ١ و٣١.") : error.Message;
            if (error is ArgumentException && EditorTabs.SelectedIndex==1)
                message=L("Use a unique profile name and speeds from 0.01 to 10,000 Mbps or 0 for unlimited.",
                    "اختر اسمًا فريدًا وسرعات بين 0.01 و10000 ميجابت في الثانية أو صفرًا لسرعة غير محدودة.");
            ThemedMessageDialog.Show(L("Cannot save changes. ","تعذّر حفظ التغييرات. ")+message,((TabItem)EditorTabs.SelectedItem).Header.ToString()!,MessageBoxButton.OK,MessageBoxImage.Warning);
            return false;
        }
    }

    private void Save_Click(object sender,RoutedEventArgs e)
    {
        SyncDevices();
        if (!Save.IsEnabled) return;
        var members=_selected.ToArray();
        if (members.Any(m=>_read().For(m) is { } owner && owner.Id!=_id) &&
            !Confirm("Move the selected devices into this group?","نقل الأجهزة المحددة لهذه المجموعة؟")) return;
        var profile=SelectedProfileId;
        if (Commit(p=>{
            if (_loadedCycle!=default && p.Groups.Find(g=>g.Id==_id)?.Cycle!=_loadedCycle)
                throw new InvalidOperationException(L("Cycle changed. Reopen the group.","بدأت دورة جديدة. أعد فتح المجموعة."));
            static long Bytes(string text)
            {
                if (!decimal.TryParse(text,out var value) || value<0 || value>long.MaxValue/(decimal)Mb) throw new ArgumentException(L("Invalid allowance","كوتة غير صالحة"));
                return (long)(value*Mb);
            }
            var old=p.Groups.Find(g=>g.Id==_id);
            var shared=Shared.IsChecked==true;
            if(!NetworkPolicy.TryRate(AfterDown.Text,out var down) || !NetworkPolicy.TryRate(AfterUp.Text,out var up) || down==0 || up==0)
                throw new ArgumentException();
            p.SaveGroup(_id,GroupName.Text,members,profile,shared,shared ? Bytes(Quota.Text) : old?.Allowance??0,
                shared ? (int.TryParse(Day.Text,out var day)?day:0) : old?.RenewalDay??1,
                shared ? Carry.IsChecked==true : old?.CarryOver??false,DateTime.Today,ShareSpeed.IsChecked==true,(double)down,(double)up);
            var i=p.Groups.FindIndex(g=>g.Id==_id);
            if (shared) p.Groups[i]=p.Groups[i] with { Extra=Bytes(Extra.Text) };
        })) { Search.Clear();Reload(_id); }
    }
    private void Reset_Click(object sender,RoutedEventArgs e)
    {
        if (Confirm("Reset shared usage only?","تصفير استهلاك المجموعة فقط؟") && Commit(p=>{
            if (p.Groups.Find(g=>g.Id==_id)?.Cycle!=_loadedCycle)
                throw new InvalidOperationException(L("Cycle changed. Reopen the group.","بدأت دورة جديدة. أعد فتح المجموعة."));
            p.ResetGroup(_id);
        })) RefreshUsage();
    }
    private void Delete_Click(object sender,RoutedEventArgs e)
    {
        if (Confirm("Delete this group and its limits? Devices will keep their own settings.","حذف المجموعة وحدودها مع الاحتفاظ بإعدادات الأجهزة الفردية؟") &&
            Commit(p=>p.DeleteGroup(_id))) Reload(null);
    }
    private Guid? EditingProfile => (ProfileList.SelectedItem as ProfileChoice)?.Id;

    private void ReloadProfileList(Guid? selected)
    {
        _loading=true;
        ProfileList.ItemsSource=Choices().ToArray();
        ProfileList.SelectedValue=selected;
        _loading=false;
        LoadProfile();
    }

    private void SelectProfile(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || EditingProfile==_loadedProfile) return;
        if (ProfileChanged && !ConfirmDiscard())
        {
            _loading=true;
            ProfileList.SelectedValue=_loadedProfile;
            _loading=false;
            return;
        }
        LoadProfile();
    }

    private void LoadProfile()
    {
        var profile=_read().Profiles.Find(p=>p.Id==EditingProfile);
        ProfileHeading.Text=profile==null ? L("New speed profile","باقة سرعة جديدة") : L("Edit speed profile","تعديل باقة السرعة");
        ProfileName.Text=profile?.Name??"";
        DownRate.Text=(profile?.Down??0).ToString();
        UpRate.Text=(profile?.Up??0).ToString();
        _loadedProfile=EditingProfile;
        _profileBaseline=ProfileFields();
        RefreshProfileUse();
    }

    private void RefreshProfileUse()
    {
        var id=EditingProfile;
        var groups=_read().Groups.Where(g=>id.HasValue && g.ProfileId==id).Select(g=>g.Name).ToArray();
        ProfileUse.Text=groups.Length==0 ? "" : L("Used by ","مستخدمة في ")+string.Join(", ",groups);
        DeleteProfile.IsEnabled=id.HasValue && groups.Length==0;
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileChanged && !ConfirmDiscard()) return;
        ReloadProfileList(null);
        ProfileName.Focus();
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var id=EditingProfile??Guid.NewGuid();
        if (_read().Groups.Any(g=>g.ProfileId==id) && !Confirm("Apply new speeds to all groups using this profile?","تطبيق السرعات الجديدة على كل المجموعات المرتبطة؟")) return;
        var selection=SelectedProfileId;
        if (Commit(p=>{
            if (!NetworkPolicy.TryRate(DownRate.Text,out var d) || !NetworkPolicy.TryRate(UpRate.Text,out var u))
                throw new ArgumentException();
            p.SaveProfile(new(id,ProfileName.Text.Trim(),(double)d,(double)u));
        }))
        {
            ReloadProfileList(id);
            LoadProfiles(selection);
        }
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        var selection=SelectedProfileId;
        if (EditingProfile is Guid id && Confirm("Delete this profile?","حذف الباقة؟") &&
            Commit(p=>p.DeleteUnusedProfile(id)))
        {
            ReloadProfileList(null);
            LoadProfiles(selection);
        }
    }
}
