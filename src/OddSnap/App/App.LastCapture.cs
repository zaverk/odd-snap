using System.IO;
using OddSnap.Models;
using OddSnap.Services;
using OddSnap.UI;

namespace OddSnap;

/// <summary>
/// The tray's "Upload last screenshot": uploads the most recent saved screenshot (for
/// example one copied with Ctrl+C) and copies its link. A screenshot that was already
/// uploaded just gets its link copied again.
/// </summary>
public partial class App
{
    private string? _lastCaptureFilePath;
    private HistoryEntry? _lastCaptureHistoryEntry;

    private void RememberLastCapture(string? filePath, HistoryEntry? historyEntry)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return;

        _lastCaptureFilePath = filePath;
        _lastCaptureHistoryEntry = historyEntry;
    }

    private void UploadLastCapture()
    {
        var (filePath, entry) = ResolveLastCapture();
        if (filePath is null)
        {
            ToastWindow.Show(ToastSpec.Standard(
                "Nothing to upload",
                "Take a screenshot first. Uploading needs saved screenshots, so turn on saving if it is off.") with { SuppressSound = true });
            return;
        }

        if (!string.IsNullOrWhiteSpace(entry?.UploadUrl))
        {
            try
            {
                ClipboardService.CopyTextToClipboard(entry.UploadUrl);
                var host = Uri.TryCreate(entry.UploadUrl, UriKind.Absolute, out var uri) ? uri.Host : "link";
                ToastWindow.Show(ToastSpec.Standard(
                    "Link copied",
                    string.Format(LocalizationService.Translate("Already uploaded · {0}"), host),
                    filePath) with { SuppressSound = true });
            }
            catch (Exception ex)
            {
                ToastWindow.ShowError("Copy failed", ex.Message, filePath);
            }
            return;
        }

        _ = UploadFileAsync(filePath, "Screenshot", entry);
    }

    private (string? FilePath, HistoryEntry? Entry) ResolveLastCapture()
    {
        if (_lastCaptureFilePath is { } remembered && File.Exists(remembered))
            return (remembered, _lastCaptureHistoryEntry ?? FindHistoryEntry(remembered));

        // After a restart: the newest screenshot in history whose file still exists.
        if (_settingsService?.Settings.SaveHistory != true)
            return (null, null);

        var newest = EnsureHistoryService().ImageEntries
            .Where(e => !string.IsNullOrWhiteSpace(e.FilePath) && File.Exists(e.FilePath))
            .OrderByDescending(e => e.CapturedAt)
            .FirstOrDefault();
        return newest is null ? (null, null) : (newest.FilePath, newest);
    }

    private HistoryEntry? FindHistoryEntry(string filePath)
        => _historyService?.Entries.FirstOrDefault(e =>
            string.Equals(e.FilePath, filePath, StringComparison.OrdinalIgnoreCase));
}
