using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using HotspotManager.Services;

namespace HotspotManager.Controls;

public sealed class SiteIcon : Grid
{
    private readonly System.Windows.Controls.Image _image=new() { Stretch=System.Windows.Media.Stretch.Uniform };
    private readonly TextBlock _letter=new() { FontSize=12, FontWeight=FontWeights.Bold,
        Foreground=System.Windows.Media.Brushes.White,Margin=new Thickness(0),
        HorizontalAlignment=System.Windows.HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
    private readonly Border _badge=new() { CornerRadius=new CornerRadius(4) };
    private static readonly System.Windows.Media.Brush[] Colors=[
        System.Windows.Media.Brushes.SteelBlue,System.Windows.Media.Brushes.Teal,System.Windows.Media.Brushes.Indigo,
        System.Windows.Media.Brushes.Sienna,System.Windows.Media.Brushes.DarkSlateBlue,System.Windows.Media.Brushes.DarkCyan];
    private int _revision;
    public SiteIcon()
    {
        Width=Height=20;
        _badge.Child=_letter;
        Children.Add(_badge);
        Children.Add(_image);
        Loaded+=(_,_)=>LoadIcon();
        Unloaded+=(_,_)=>_revision++;
    }
    public string Domain { get=>(string)GetValue(DomainProperty);set=>SetValue(DomainProperty,value); }
    public static readonly DependencyProperty DomainProperty=DependencyProperty.Register(nameof(Domain),
        typeof(string),typeof(SiteIcon),new PropertyMetadata("",(o,_)=>{if(o is SiteIcon {IsLoaded:true} icon)icon.LoadIcon();}));
    private async void LoadIcon()
    {
        int revision=++_revision;
        _image.Source=null;
        var host=(Domain??"").Trim().ToLowerInvariant();
        if(host.StartsWith("www.",StringComparison.Ordinal)) host=host[4..];
        _badge.Visibility=host.Length==0 ? Visibility.Collapsed : Visibility.Visible;
        _letter.Text=host.Length==0?"":System.Globalization.StringInfo.GetNextTextElement(host).ToUpperInvariant();
        uint hash=0;
        foreach(char c in host) hash=unchecked(hash*31+c);
        _badge.Background=Colors[hash%Colors.Length];
        try
        {
            if(await SiteIcons.Shared.Get(Domain) is not { } bytes || revision!=_revision)return;
            using var stream=new MemoryStream(bytes);
            _image.Source=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
            _badge.Visibility=Visibility.Collapsed;
        }
        catch(Exception){ /* Keep the local initial. */ }
    }
}
