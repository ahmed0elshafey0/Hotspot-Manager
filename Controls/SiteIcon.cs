using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using HotspotManager.Services;

namespace HotspotManager.Controls;

public sealed class SiteIcon : Grid
{
    private readonly System.Windows.Controls.Image _image=new() { Stretch=System.Windows.Media.Stretch.Uniform };
    private readonly TextBlock _globe=new() { Text="\uE774",FontFamily=new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
        FontSize=17,HorizontalAlignment=System.Windows.HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
    private int _revision;
    public SiteIcon()
    {
        Width=Height=20;
        _globe.SetResourceReference(TextBlock.ForegroundProperty,"MutedBrush");
        Children.Add(_globe);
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
        _image.Source=null;_globe.Visibility=Visibility.Visible;
        try
        {
            if(await SiteIcons.Shared.Get(Domain) is not { } bytes || revision!=_revision)return;
            using var stream=new MemoryStream(bytes);
            _image.Source=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];
            _globe.Visibility=Visibility.Collapsed;
        }
        catch(Exception){ /* Keep the offline globe. */ }
    }
}
