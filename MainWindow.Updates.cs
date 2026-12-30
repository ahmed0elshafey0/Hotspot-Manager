using HotspotManager.Engine;
using System.IO;
using System.Windows;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    private CancellationTokenSource? _transfer;
    private bool _discard;
    private GitHubUpdateService.ReleaseInfo? _pendingUpdate;

    private void ShowPendingUpdate(object sender,RoutedEventArgs e)
    {
        MainTabControl.SelectedIndex=5;
        AboutTabs.SelectedIndex=0;
        Dispatcher.InvokeAsync(()=>UpdateCard.BringIntoView(),
            System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void ClearPending()
    {
        _pendingUpdate=null;
        _downloadedUpdatePath=null;
        PendingUpdateNotice.Visibility=InstallUpdateButton.Visibility=Visibility.Collapsed;
        TransferBadge.Text="";
    }

    internal static string CompactNotes(string notes,bool arabic)
    {
        var lines=notes.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        var language=arabic?"## العربية":"## English";
        int index=Array.FindIndex(lines,line=>line.Equals(language,StringComparison.OrdinalIgnoreCase));
        var section=index<0?lines.AsEnumerable():lines.Skip(index+1).TakeWhile(line=>!line.StartsWith("## "));
        return string.Join("\n",section.Where(line=>line.StartsWith("- ") &&
            !line.StartsWith("- Windows x64 installer:") && !line.StartsWith("- SHA-256") &&
            !line.StartsWith("- The installer updates") && !line.StartsWith("- RoutePilot 1.0.") &&
            (index>=0 || line.Any(c=>c is >= '\u0600' and <= '\u06ff')==arabic))
            .Take(10).Select(line=>"• "+line[2..]));
    }

    private void ShowUpdateDetails(GitHubUpdateService.ReleaseInfo? release)
    {
        UpdateCurrentVersionText.Visibility=release==null?Visibility.Visible:Visibility.Collapsed;
        UpdateNotes.IsExpanded=false;
        ReleaseDetails.Text=release==null?"":CompactNotes(release.Notes,UiLanguage.Current.Arabic);
        UpdateNotes.Visibility=ReleaseDetails.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
    }

    private void ShowVerifiedUpdate(GitHubUpdateService.ReleaseInfo release,string path)
    {
        _pendingUpdate=_availableUpdate=release;
        _downloadedUpdatePath=path;
        ShowUpdateDetails(release);
        TransferBar.Value=100;
        TransferBadge.Text=$"✓ {release.Version}";
        TransferReadout.Text=GitHubUpdateService.Amount(release.Size)+"  ·  100%";
        TransferReadout.Visibility=Visibility.Visible;
        PendingUpdateNotice.Visibility=InstallUpdateButton.Visibility=Visibility.Visible;
        PendingUpdateNotice.ToolTip=InstallUpdateButton.ToolTip=$"RoutePilot {release.Version}";
        DownloadUpdateButton.Visibility=CancelUpdateButton.Visibility=Visibility.Collapsed;
        UpdateStatusText.Message=T($"Version {release.Version} ready to install",$"الإصدار {release.Version} جاهز للتثبيت");
        UpdateStatusText.Foreground=ThemeService.Brush("SuccessBrush");
    }

    private void PauseUpdate_Click(object sender, RoutedEventArgs e) => _transfer?.Cancel();

    private void CancelUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate == null) return;
        if (_transfer != null)
        {
            _discard = true;
            _transfer.Cancel();
            return;
        }
        ClearPartial(_availableUpdate);
    }

    private void ClearPartial(GitHubUpdateService.ReleaseInfo release)
    {
        try
        {
            GitHubUpdateService.Discard(release);
            _updateFailed=false;
            TransferReadout.Visibility = TransferBar.Visibility = CancelUpdateButton.Visibility = Visibility.Collapsed;
            TransferBadge.Text = _pendingUpdate==null?"":$"✓ {_pendingUpdate.Version}";
            UpdateStatusText.Message = UiLanguage.Current["CancelledTransfer"];
            DownloadUpdateButton.Content = UiLanguage.Current["DownloadUpdate"];
        }
        catch (Exception ex) { _updateFailed=true; UpdateStatusText.Message = ex.Message; }
    }

    private async void DownloadUpdate_Click(object sender, RoutedEventArgs e) => await DownloadUpdateAsync();

    private async Task DownloadUpdateAsync()
    {
        if (_availableUpdate is not { } release || _transfer != null || _updateCheckInProgress) return;
        using var cancellation = new CancellationTokenSource();
        _transfer = cancellation;
        _webProgress=null;
        _updateFailed=false;
        _discard = false;
        DownloadUpdateButton.Visibility = Visibility.Collapsed;
        CheckForUpdatesButton.IsEnabled = InstallUpdateButton.IsEnabled = false;
        TransferReadout.Visibility=Visibility.Collapsed;
        TransferBar.Visibility = CancelUpdateButton.Visibility = PauseUpdateButton.Visibility = Visibility.Visible;
        TransferBar.Value = 0;
        TransferBadge.Text = $"↓ {release.Version}";
        UpdateStatusText.Message = T($"Downloading {release.Version}",$"جارٍ تنزيل {release.Version}");
        UpdateStatusText.Foreground = ThemeService.Brush("WarningBrush");
        var progress = new Progress<GitHubUpdateService.Transfer>(p =>
        {
            if (_transfer != cancellation || cancellation.IsCancellationRequested) return;
            _webProgress=p;
            TransferBar.Value = p.Percent;
            TransferBadge.Text = $"↓ {p.Percent}%";
            var size = GitHubUpdateService.Amount(p.Received)+" / "+GitHubUpdateService.Amount(p.Total);
            TransferReadout.Visibility=Visibility.Visible;
            TransferReadout.Text=$"{p.Percent}%   {size}   ↓ {GitHubUpdateService.Amount(p.Speed)}/s   ◷ {GitHubUpdateService.Remaining(p)}";
            if (p.Received==p.Total) UpdateStatusText.Message=UiLanguage.Current["VerifyingTransfer"];
        });
        try
        {
            var path = await _updateService.DownloadAndVerifyAsync(release,progress,cancellation.Token);
            ShowVerifiedUpdate(release,path);
            if (!_exiting) ShowNotification(NotificationKind.SoftwareUpdate,UiLanguage.Current["UpdateReadyNotice"],$"RoutePilot {release.Version}");
        }
        catch (Exception ex)
        {
            DownloadUpdateButton.Visibility = Visibility.Visible;
            bool paused = cancellation.IsCancellationRequested;
            _updateFailed=!paused;
            DownloadUpdateButton.Content = UiLanguage.Current[paused ? "ResumeTransfer" : "RetryTransfer"];
            TransferBadge.Text = paused ? "Ⅱ" : "!";
            UpdateStatusText.Message = paused ? UiLanguage.Current["PauseTransfer"] : "Update download failed: " + ex.Message;
            if (_discard) ClearPartial(release);
        }
        finally
        {
            PauseUpdateButton.Visibility = Visibility.Collapsed;
            CheckForUpdatesButton.IsEnabled = InstallUpdateButton.IsEnabled = true;
            _transfer = null;
        }
    }
}
