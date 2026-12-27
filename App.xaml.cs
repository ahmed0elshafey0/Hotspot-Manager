namespace HotspotManager;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        Services.ThemeService.Initialize();
        base.OnStartup(e);
    }
}
