using System.IO;
using System.Windows;
using OddSnap.Capture;
using OddSnap.Services;

namespace OddSnap.UI;

public partial class SettingsWindow
{
    private bool _ffmpegJobRunning;

    private async void RefreshFfmpegStatus()
    {
        if (_ffmpegJobRunning)
            return;

        string? path;
        try
        {
            // The lookup may start "where", so keep it off the UI thread.
            path = await Task.Run(VideoRecorder.FindFfmpeg);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("settings.ffmpeg-status", "Failed to look up FFmpeg.", ex);
            path = null;
        }

        if (_ffmpegJobRunning)
            return;

        FfmpegProgressBar.Visibility = Visibility.Collapsed;
        FfmpegInstallBtn.IsEnabled = true;

        if (FfmpegRuntimeService.IsDownloaded)
        {
            FfmpegStatusText.Text = LocalizationService.Translate("Installed. Video recording is ready.");
            FfmpegInstallBtn.Content = LocalizationService.Translate("Uninstall");
            FfmpegInstallBtn.Visibility = Visibility.Visible;
        }
        else if (path is not null)
        {
            FfmpegStatusText.Text = string.Format(LocalizationService.Translate("Found at {0}"), path);
            FfmpegInstallBtn.Visibility = Visibility.Collapsed;
        }
        else
        {
            FfmpegStatusText.Text = LocalizationService.Translate("Not installed. Install it to record MP4, WebM and MKV videos.");
            FfmpegInstallBtn.Content = LocalizationService.Translate("Install");
            FfmpegInstallBtn.Visibility = Visibility.Visible;
        }
    }

    private async void FfmpegInstallBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_ffmpegJobRunning)
            return;

        if (FfmpegRuntimeService.IsDownloaded)
        {
            if (!FfmpegRuntimeService.Remove())
            {
                ToastWindow.ShowError(
                    LocalizationService.Translate("Couldn't remove FFmpeg"),
                    LocalizationService.Translate("Close any running recording and try again."));
            }

            RefreshFfmpegStatus();
            return;
        }

        _ffmpegJobRunning = true;
        FfmpegInstallBtn.IsEnabled = false;
        FfmpegProgressBar.Value = 0;
        FfmpegProgressBar.IsIndeterminate = true;
        FfmpegProgressBar.Visibility = Visibility.Visible;
        FfmpegStatusText.Text = LocalizationService.Translate("Downloading FFmpeg...");

        var progress = new Progress<double>(value =>
        {
            FfmpegProgressBar.IsIndeterminate = false;
            FfmpegProgressBar.Value = value;
            FfmpegStatusText.Text = string.Format(LocalizationService.Translate("Downloading FFmpeg... {0}%"), (int)Math.Round(value * 100));
        });

        try
        {
            await FfmpegRuntimeService.InstallAsync(progress);
            ToastWindow.Show(
                LocalizationService.Translate("FFmpeg installed"),
                LocalizationService.Translate("Video recording is ready."));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("settings.ffmpeg-install", ex);
            ToastWindow.ShowError(
                LocalizationService.Translate("FFmpeg install failed"),
                LocalizationService.Translate("Check your internet connection and try again.") + "\n" + ex.Message);
        }
        finally
        {
            _ffmpegJobRunning = false;
            RefreshFfmpegStatus();
        }
    }
}
