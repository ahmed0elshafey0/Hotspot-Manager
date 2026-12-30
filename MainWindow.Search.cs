using System.Windows;
using System.Windows.Controls;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    private bool _searchOpen;

    private async Task OpenSearchAsync()
    {
        if (_searchOpen || _exiting) return;
        _searchOpen=true;
        try
        {
            var entries=new List<SearchEntry>();
            void About(int tab,FrameworkElement? control=null)
            {
                MainTabControl.SelectedIndex=5;
                AboutTabs.SelectedIndex=tab;
                if(control!=null) Dispatcher.InvokeAsync(()=>control.BringIntoView(),System.Windows.Threading.DispatcherPriority.Loaded);
            }
            void Report(int tab,string filter="")
            {
                MainTabControl.SelectedIndex=3;
                ReportsTabs.SelectedIndex=tab;
                if (filter.Length > 0 && ReportFilterPanel.Visibility != Visibility.Visible)
                    ToggleReportFilters(this, new RoutedEventArgs());
                ReportSearchBox.Text=filter;
            }
            void Groups(Guid? group,Guid? profile)
            {
                MainTabControl.SelectedIndex = 2;
                DeviceTabs.SelectedIndex = 3;
                if (GroupHost.Content is GroupsEditor editor) editor.SelectSearchResult(group, profile);
            }
            var settings=T("Settings","الإعدادات");
            var reports=T("Reports","التقارير");
            entries.Add(new(T("Software updates","تحديثات البرنامج"),settings,()=>About(0,UpdateCard),"update download install تحديث تنزيل تثبيت"));
            entries.Add(new(T("Appearance and startup","المظهر وبدء التشغيل"),settings,()=>About(0),"theme settings language اللغة الثيم ويندوز"));
            entries.Add(new(T("Notifications","الإشعارات"),settings,()=>About(1),"alerts notifications تنبيهات"));
            entries.Add(new(T("Web dashboard","لوحة الويب"),settings,()=>About(2),"web login password sessions تسجيل الدخول الجلسات كلمة المرور"));
            entries.Add(new(T("Privacy","الخصوصية"),settings,()=>About(3),"privacy"));
            entries.Add(new(T("Routing","التوجيه"),"Wi-Fi · Ethernet · ICS",()=>MainTabControl.SelectedIndex=1,"hotspot gateway dns بوابة"));
            entries.Add(new(T("Network monitor","المراقبة"),T("Network map and diagnostics","خريطة الشبكة والتشخيص"),()=>OpenMonitor(this,new RoutedEventArgs()),"topology monitor"));
            entries.Add(new(T("Profiles and groups","الباقات والمجموعات"),T("Shared quota","الكوتة المشتركة"),()=>Groups(null,null),"profiles groups"));
            foreach(var tab in ReportsTabs.Items.OfType<TabItem>())
            {
                var index=ReportsTabs.Items.IndexOf(tab);
                entries.Add(new(tab.Header?.ToString()??reports,reports,()=>Report(index),"reports تقارير"));
            }
            foreach(var d in _allDevices)
                entries.Add(new(d.DeviceType,d.IpAddress+" · "+d.MacAddress,()=>{
                    MainTabControl.SelectedIndex=2;
                    DeviceTabs.SelectedIndex=0;DeviceFilterComboBox.SelectedIndex=0;
                    DevicesTool.SetOpen(true, false);
                    DeviceSearchBox.Text=d.MacAddress;
                },d.DetectedName+" "+d.UserAlias+" device جهاز"));
            foreach(var g in _quotaState.Policies.Groups)
                entries.Add(new(g.Name,T("Group","مجموعة")+" · "+g.Members.Length,()=>Groups(g.Id,null),"group مجموعة"));
            foreach(var p in _quotaState.Policies.Profiles)
                entries.Add(new(p.Name,T("Speed profile","باقة السرعة")+$" · ↓ {p.Down} ↑ {p.Up} Mbps",()=>Groups(null,p.Id),"profile باقة"));
            foreach(var rule in _engineSettings.SiteRules.Where(r=>RuleTab(r)>0))
            {
                int tab=RuleTab(rule);
                if(tab==2 && rule.Clients.Length==0)continue;
                entries.Add(new(rule.Domain,UiLanguage.Current[tab==1?"RPSchedule":"RPClients"]+" · "+string.Join(", ",rule.Clients),()=>{
                    MainTabControl.SelectedIndex=4;
                    PolicyTabs.SelectedIndex=tab;
                    if(tab==2)_policyMac=rule.Clients[0];
                    OpenPolicyPage();
                    var item=PolicyList.Items.OfType<PolicyRow>().FirstOrDefault(r=>r.Id==rule.Id);
                    if(item!=null){PolicyList.SelectedItem=item;PolicyList.ScrollIntoView(item);}
                },"rule site حظر موقع"));
            }
            if(_databaseReady)
            {
                var records=await Task.Run(()=>(
                    Rules:_database.GetWebsiteBlockRules(),
                    Domains:_database.GetSiteVisitReports(1000).Select(v=>v.Domain).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()));
                if(_exiting)return;
                foreach(var r in records.Rules)
                    entries.Add(new(r.Domain,UiLanguage.Current["RPGlobal"],()=>{
                        MainTabControl.SelectedIndex=4;PolicyTabs.SelectedIndex=0;
                        SitesTool.SetOpen(true, false);
                        WebsiteSearchBox.Text=r.Domain;
                    },"rule site حظر موقع"));
                foreach(var domain in records.Domains)
                    entries.Add(new(domain,UiLanguage.Current["SiteVisits"],()=>Report(2,domain),"domain website سجل موقع"));
            }
            var search=new SearchWindow(entries) { Owner=this };
            if(search.ShowDialog()==true && !_exiting)search.Selection?.Open();
        }
        catch(Exception error)
        {
            if(!_exiting)ThemedMessageDialog.Show(error.Message,T("Search","البحث"),MessageBoxButton.OK,MessageBoxImage.Warning);
        }
        finally { _searchOpen=false; }
    }
}
