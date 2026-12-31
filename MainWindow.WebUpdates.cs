using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    private GitHubUpdateService.Transfer? _webProgress;
    private bool _updateFailed, _checkedForUpdate;
    private long _nextWebCheck;
    private Guid _updateToken;
    private (string? Available, string? Ready, bool Busy, bool Active, bool Partial, bool Cancelled) _updateIdentity;

    private object DashboardUpdate(WebCommand command)
    {
        var release=_availableUpdate;
        var retry=_updateService.RetryAt;
        var canCheck=Environment.TickCount64>=_nextWebCheck && !(retry>DateTimeOffset.UtcNow);
        var ready=_pendingUpdate;
        var active=_transfer!=null;
        var cancelling=_transfer?.IsCancellationRequested==true;
        var canDownload=release!=null && release!=ready && !active && !_updateCheckInProgress;
        var partial=canDownload && GitHubUpdateService.CanResume(release!);
        var identity=(release?.Sha256,ready?.Sha256,_updateCheckInProgress,active,partial,cancelling);
        if(_updateToken==Guid.Empty || identity!=_updateIdentity)
        {
            _updateIdentity=identity;
            _updateToken=Guid.NewGuid();
        }
        if (command.Action=="updateControl")
        {
            if (command.DeviceToken!=_updateToken || cancelling || _updateCheckInProgress)
                throw new DashboardConflictException();
            _updateToken=Guid.Empty;
            switch(command.Preference)
            {
                case "check" when !active && canCheck:
                    _nextWebCheck=Environment.TickCount64+30000;
                    _=CheckForUpdatesAsync(silent:true,webCheck:true);
                    break;
                case "download" when canDownload && command.Consent:
                    _=DownloadUpdateAsync();
                    break;
                case "pause" when active:
                    _transfer!.Cancel();
                    break;
                case "discard" when command.Consent && (active || partial):
                    if (_transfer!=null) { _discard=true; _transfer.Cancel(); }
                    else ClearPartial(release!);
                    break;
                case "install" when !active && ready!=null && command.Consent:
                    // Never accept a remote path, launch an installer directly, or stop sharing here.
                    ShowFromTray();
                    ShowPendingUpdate(this,new System.Windows.RoutedEventArgs());
                    break;
                default: throw new ArgumentException();
            }
            return DashboardUpdate(new("updateStatus"));
        }
        var progress=active?_webProgress:null;
        return new { token=_updateToken, current=CurrentAppVersion().ToString(), available=release?.Version.ToString(),
            ready=ready?.Version.ToString(), checking=_updateCheckInProgress, active, cancelling, partial, canDownload,
            checkedForUpdate=_checkedForUpdate, failed=_updateFailed, canCheck, retry,
            percent=progress?.Percent??0,
            size=release==null ? null : GitHubUpdateService.Amount(release.Size),
            received=progress==null ? null : GitHubUpdateService.Amount(progress.Received),
            speed=progress==null ? null : GitHubUpdateService.Amount(progress.Speed),
            remaining=progress==null ? null : GitHubUpdateService.Remaining(progress) };
    }
}
