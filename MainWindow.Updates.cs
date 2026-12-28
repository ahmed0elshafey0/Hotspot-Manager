using System.IO;
using System.Windows;
using HotspotManager.Services;

namespace HotspotManager;

public partial class MainWindow
{
    private CancellationTokenSource? _transfer;
    private bool _discard;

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
            TransferBar.Visibility = CancelUpdateButton.Visibility = Visibility.Collapsed;
            TransferBadge.Text = "";
            UpdateStatusText.Message = UiLanguage.Current["CancelledTransfer"];
            DownloadUpdateButton.Content = UiLanguage.Current["DownloadUpdate"];
        }
        catch (Exception ex) { UpdateStatusText.Message = ex.Message; }
    }

    private async void DownloadUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is not { } release || _transfer != null || _updateCheckInProgress) return;
        using var cancellation = new CancellationTokenSource();
        _transfer = cancellation;
        _discard = false;
        DownloadUpdateButton.Visibility = Visibility.Collapsed;
        CheckForUpdatesButton.IsEnabled = false;
        TransferBar.Visibility = CancelUpdateButton.Visibility = PauseUpdateButton.Visibility = Visibility.Visible;
        TransferBar.Value = 0;
        TransferBadge.Text = $"↓ {release.Version}";
        UpdateStatusText.Message = $"RoutePilot {CurrentAppVersion()} → {release.Version}";
        UpdateStatusText.Foreground = ThemeService.Brush("WarningBrush");
        var progress = new Progress<GitHubUpdateService.Transfer>(p =>
        {
            if (_transfer != cancellation || cancellation.IsCancellationRequested) return;
            TransferBar.Value = p.Percent;
            TransferBadge.Text = $"↓ {p.Percent}%";
            var eta = TimeSpan.FromSeconds(Math.Min(86400*99, (p.Total-p.Received)/p.Speed));
            UpdateStatusText.Message = p.Received == p.Total ? UiLanguage.Current["VerifyingTransfer"] :
                $"{release.Version} · {p.Percent}%   {p.Received/1048576d:F1} / {p.Total/1048576d:F1} MiB   {p.Speed/1024:F0} KiB/s   ◷ {eta:g}";
        });
        try
        {
            _downloadedUpdatePath = await _updateService.DownloadAndVerifyAsync(release, progress, cancellation.Token);
            TransferBar.Value = 100;
            TransferBadge.Text = $"✓ {release.Version}";
            InstallUpdateButton.Visibility = Visibility.Visible;
            CancelUpdateButton.Visibility = Visibility.Collapsed;
            UpdateStatusText.Message = $"Download verified successfully (SHA-256). Ready to install version {release.Version}.";
            UpdateStatusText.Foreground = ThemeService.Brush("SuccessBrush");
        }
        catch (Exception ex)
        {
            DownloadUpdateButton.Visibility = Visibility.Visible;
            bool paused = cancellation.IsCancellationRequested;
            DownloadUpdateButton.Content = UiLanguage.Current[paused ? "ResumeTransfer" : "RetryTransfer"];
            TransferBadge.Text = paused ? "Ⅱ" : "!";
            UpdateStatusText.Message = paused ? UiLanguage.Current["PauseTransfer"] : "Update download failed: " + ex.Message;
            if (_discard) ClearPartial(release);
        }
        finally
        {
            PauseUpdateButton.Visibility = Visibility.Collapsed;
            CheckForUpdatesButton.IsEnabled = true;
            _transfer = null;
        }
    }
}
