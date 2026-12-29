using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HotspotManager.Services;
using Button=System.Windows.Controls.Button;
using Point=System.Windows.Point;
using FontFamily=System.Windows.Media.FontFamily;
using Orientation=System.Windows.Controls.Orientation;
using MouseEventArgs=System.Windows.Input.MouseEventArgs;

namespace HotspotManager;

internal sealed record MapClient(string Name,string Mac,string Ip,bool Online,string Speed,string Monthly,
    string Quota,string Group,string Profile,bool Allowed)
{
    // A visual hint from the display name, never an identity or policy signal.
    public string Glyph => Name.ToLowerInvariant() switch
    {
        var n when n.Contains("ipad")||n.Contains("tablet")||n.Contains("تابلت") => "\uE70A",
        var n when n.Contains("phone")||n.Contains("android")||n.Contains("هاتف") => "\uE8EA",
        var n when n.Contains("laptop")||n.Contains("macbook")||n.Contains("لابتوب") => "\uE7F8",
        var n when n.Contains("desktop")||n.Contains("كمبيوتر") => "\uE977",
        var n when n.Contains("tv")||n.Contains("تلفاز") => "\uE7F4",
        var n when n.Contains("router")||n.Contains("راوتر") => "\uE968",
        var n when n.Contains("access point")||n.Contains("نقطة وصول") => "\uE701",
        _ => "\uE9CE"
    };
}

internal sealed record LogicalNetwork(string Source,string? Router,string Output,bool Active,MapClient[] Clients);

public partial class TopologyWindow : Window
{
    private readonly Func<LogicalNetwork> _read;
    private LogicalNetwork _data;
    private string? _selected;
    private Point _origin;
    private double _left,_top;
    private static string L(string en,string ar)=>UiLanguage.Current.Arabic?ar:en;
    internal TopologyWindow(Func<LogicalNetwork> read)
    {
        _read=read;
        _data=read();
        InitializeComponent();
        FlowDirection=UiLanguage.Current.Direction;
        Title=Heading.Text=L("Network map","خريطة الشبكة");
        Explanation.Text=L("Logical view only. Devices are grouped by status, not physical wiring. Icons are name-based hints. Drag the background to pan.",
            "خريطة منطقية حسب حالة الأجهزة. لا تحدد التوصيلات الفعلية. الأيقونات تقديرية من الأسماء. اسحب الخلفية للتحريك.");
        SearchLabel.Text=L("Find","بحث");
        Online.Content=L("Online only","المتصلون فقط");
        RefreshMap.Content=L("Refresh","تحديث");
        Fit.Content=L("Fit to screen","احتواء الشاشة");
        Smaller.ToolTip=L("Zoom out","تصغير");
        Larger.ToolTip=L("Zoom in","تكبير");
        SourceInitialized+=(_,_)=>WindowTitleBarTheme.Apply(this);
        Loaded+=(_,_)=>{DrawMap();FitMap();};
    }

    private void Refresh_Click(object sender,RoutedEventArgs e){ _data=_read();DrawMap(); }
    private void Filter(object sender,RoutedEventArgs e){ if(IsLoaded)DrawMap(); }

    private void DrawMap()
    {
        string query=Search.Text.Trim();
        var visible=_data.Clients.Where(d=>(Online.IsChecked!=true||d.Online) &&
            new[]{d.Name,d.Ip,d.Mac,d.Group,d.Profile}.Any(v=>v.Contains(query,StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(d=>d.Online).ThenBy(d=>d.Name).ToArray();
        var cols=Math.Clamp((int)Math.Ceiling(Math.Sqrt(visible.Length)),3,10);
        Map.Children.Clear();
        Map.Width=cols*222;
        Map.Height=166+Math.Ceiling(visible.Length/(double)cols)*104;
        double mid=Map.Width/2;
        void Link(double x,double y,double endX,double endY)
        {
            var line=new System.Windows.Shapes.Line { X1=x,Y1=y,X2=endX,Y2=endY,StrokeThickness=1.5,IsHitTestVisible=false };
            line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"StrongEdgeBrush");
            Map.Children.Add(line);
        }
        void Node(double x,double y,string icon,string title,string note,MapClient? device=null)
        {
            var content=new StackPanel { Width=182,FlowDirection=UiLanguage.Current.Direction };
            var header=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=System.Windows.HorizontalAlignment.Center };
            header.Children.Add(new TextBlock { Text=icon,FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=18,Margin=new Thickness(0,0,7,0) });
            header.Children.Add(new TextBlock { Text=title,MaxWidth=152,FontWeight=FontWeights.SemiBold,
                TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap });
            content.Children.Add(header);
            var subtitle=new TextBlock { Text=note,TextAlignment=TextAlignment.Center,Margin=new Thickness(0,5,0,0),
                TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap };
            subtitle.SetResourceReference(TextBlock.ForegroundProperty,device?.Online==true?"SuccessBrush":"MutedBrush");
            content.Children.Add(subtitle);
            FrameworkElement card;
            if(device!=null)
            {
                var pick=new Button { Content=content,Tag=device.Mac,Padding=new Thickness(4),Margin=new Thickness(0) };
                pick.Click+=(_,_)=>SelectClient(device);
                card=pick;
            }
            else
            {
                var box=new Border { Child=content,CornerRadius=new CornerRadius(9),Padding=new Thickness(4,12,4,4) };
                box.SetResourceReference(Border.BackgroundProperty,"PanelBrush");
                card=box;
            }
            card.Width=198;card.Height=72;card.ToolTip=title+" · "+note;
            Canvas.SetLeft(card,x-99);Canvas.SetTop(card,y);
            Map.Children.Add(card);
        }
        Link(mid-222,54,mid+222,54);
        Node(mid-222,18,"\uE774",L("Source","المصدر")+" · "+_data.Source,
            string.IsNullOrWhiteSpace(_data.Router)?L("Gateway unknown","البوابة غير معروفة"):L("Router ","الراوتر ")+_data.Router);
        Node(mid,18,"\uE968","RoutePilot",_data.Active?L("Routing active","التوجيه نشط"):L("Routing inactive","التوجيه غير نشط"));
        Node(mid+222,18,"\uE701",L("Output","المخرج"),_data.Output);
        if(visible.Length>0) { Link(mid,90,mid,100); Link(mid,100,8,100); Link(8,100,8,146+104*((visible.Length-1)/cols)); }
        var label=new TextBlock { Text=L($"Devices · {visible.Length} / {_data.Clients.Length}",$"الأجهزة · {visible.Length} / {_data.Clients.Length}"),
            Width=Map.Width,TextAlignment=TextAlignment.Center,FontWeight=FontWeights.SemiBold };
        Canvas.SetTop(label,109);Map.Children.Add(label);
        for(int i=0;i<visible.Length;i++)
        {
            var d=visible[i];
            double y=160+104*(i/cols),x=111+222*(i%cols);
            if(i%cols==0) Link(8,y-14,111+222*(Math.Min(cols,visible.Length-i)-1),y-14);
            Link(x,y-14,x,y);
            Node(x,y,d.Glyph,d.Name,(d.Online?L("Online","متصل"):L("Offline","غير متصل"))+" · "+d.Ip,d);
        }
        SelectClient(visible.FirstOrDefault(d=>d.Mac==_selected));
    }

    private void SelectClient(MapClient? d)
    {
        _selected=d?.Mac;
        SelectedName.Text=d?.Name??L("Select a device","اختر جهازًا");
        Detail.Text=d==null?"":string.Join("   ·   ",d.Ip,d.Mac,d.Online?L("Online","متصل"):L("Offline","غير متصل"),
            d.Speed,L("Monthly ","الشهر ")+d.Monthly,L("Quota ","الحصة ")+d.Quota,L("Group ","المجموعة ")+d.Group,
            L("Profile ","الباقة ")+d.Profile,d.Allowed?L("Policy allows access","السياسة تسمح بالاتصال"):L("Access blocked","الاتصال محظور"));
    }

    private void Zoom(double scale)
    {
        MapScale.ScaleX=MapScale.ScaleY=Math.Clamp(scale,0.01,3);
        ScaleLabel.Text=$"{MapScale.ScaleX:P0}";
    }
    private void FitMap()
    {
        Viewport.UpdateLayout();
        Zoom(Math.Min(1,Math.Min(Viewport.ViewportWidth/Map.Width,Viewport.ViewportHeight/Map.Height)));
        Viewport.ScrollToHome();
    }
    private void ZoomIn(object sender,RoutedEventArgs e)=>Zoom(MapScale.ScaleX*1.25);
    private void ZoomOut(object sender,RoutedEventArgs e)=>Zoom(MapScale.ScaleX/1.25);
    private void Fit_Click(object sender,RoutedEventArgs e)=>FitMap();
    private void BeginPan(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        _origin=e.GetPosition(Viewport);
        _left=Viewport.HorizontalOffset;_top=Viewport.VerticalOffset;
        Map.CaptureMouse();
    }
    private void Pan(object sender,MouseEventArgs e)
    {
        if(!Map.IsMouseCaptured)return;
        var delta=e.GetPosition(Viewport)-_origin;
        Viewport.ScrollToHorizontalOffset(_left-delta.X);
        Viewport.ScrollToVerticalOffset(_top-delta.Y);
    }
    private void EndPan(object sender,System.Windows.Input.MouseButtonEventArgs e)=>Map.ReleaseMouseCapture();
}
