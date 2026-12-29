using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HotspotManager.Services;
using KeyEventArgs=System.Windows.Input.KeyEventArgs;

namespace HotspotManager;

internal sealed record SearchEntry(string Title,string Description,Action Open,string Keywords="")
{
    internal bool Matches(string[] terms) => terms.All(t=>Title.Contains(t,StringComparison.OrdinalIgnoreCase) ||
        Description.Contains(t,StringComparison.OrdinalIgnoreCase) || Keywords.Contains(t,StringComparison.OrdinalIgnoreCase));
}

public partial class SearchWindow : Window
{
    private readonly List<SearchEntry> _index;
    internal SearchEntry? Selection { get; private set; }
    internal SearchWindow(List<SearchEntry> index)
    {
        _index=index;
        InitializeComponent();
        FlowDirection=UiLanguage.Current.Direction;
        Title=Heading.Text=UiLanguage.Current.Arabic?"بحث في RoutePilot":"Search RoutePilot";
        SourceInitialized+=(_,_)=>WindowTitleBarTheme.Apply(this);
        Loaded+=(_,_)=>{ Refresh();Query.Focus(); };
    }
    private void Search(object sender,TextChangedEventArgs e){ if(IsLoaded)Refresh(); }
    private void Refresh()
    {
        var terms=Query.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var results=_index.Where(item=>item.Matches(terms)).Take(101).ToList();
        bool more=results.Count>100;
        if(more)results.RemoveAt(100);
        Hits.ItemsSource=results;
        Hits.SelectedIndex=results.Count>0?0:-1;
        if(results.Count>0)Hits.ScrollIntoView(results[0]);
        Hint.Text=results.Count==0?(UiLanguage.Current.Arabic?"لا توجد نتائج":"No matches"):
            (more?(UiLanguage.Current.Arabic?"أول ١٠٠ نتيجة · ":"First 100 results · "):"")+
            (UiLanguage.Current.Arabic?"↑ ↓ للاختيار · Enter للفتح · Esc للإغلاق":"↑ ↓ Select  ·  Enter Open  ·  Esc Close");
    }
    private void HandleKey(object sender,KeyEventArgs e)
    {
        switch(e.Key)
        {
            case Key.Escape: Close();break;
            case Key.Enter: Accept();break;
            case Key.Up:
            case Key.Down:
                if(Hits.Items.Count==0)return;
                Hits.SelectedIndex=Math.Clamp(Hits.SelectedIndex+(e.Key==Key.Up?-1:1),0,Hits.Items.Count-1);
                Hits.ScrollIntoView(Hits.SelectedItem);break;
            default:return;
        }
        e.Handled=true;
    }
    private void Pick(object sender,MouseButtonEventArgs e)
    {
        if(e.OriginalSource is DependencyObject item && ItemsControl.ContainerFromElement(Hits,item) is ListBoxItem)
            Accept();
    }
    private void Accept()
    {
        if (Hits.SelectedItem is not SearchEntry entry)return;
        Selection=entry;
        DialogResult=true;
    }
}
