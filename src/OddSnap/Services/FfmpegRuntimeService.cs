using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using OddSnap.Capture;

namespace OddSnap.Services;

/// <summary>
/// Optional FFmpeg download for video recording. Releases stay small; users who record
/// install it once from Settings -> Recording and it lives in the app data folder.
/// </summary>
public static class FfmpegRuntimeService
{
    private const string LatestReleaseApi = "https://api.github.com/repos/GyanD/codexffmpeg/releases/latest";
    private const string FallbackZipUrl = "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip";
    private const long MinFfmpegBytes = 10L * 1024 * 1024;

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromMinutes(15),
        DefaultRequestHeaders = { { "User-Agent", "OddSnap/1.0" } }
    };

    public static string InstallDirectory => AppStoragePaths.RuntimeDirectory("ffmpeg");
    public static string InstalledPath => Path.Combine(InstallDirectory, "ffmpeg.exe");

    /// <summary>True when OddSnap downloaded FFmpeg itself (so it can also remove it).</summary>
    public static bool IsDownloaded => File.Exists(InstalledPath);

    public static async Task InstallAsync(IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var zipUrl = await ResolveZipUrlAsync(cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(InstallDirectory);
        var zipPath = Path.Combine(InstallDirectory, "ffmpeg-download.zip");
        var tempExe = InstalledPath + ".partial";

        try
        {
            using (var response = await Http.GetAsync(zipUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var target = File.Create(zipPath);
                var buffer = new byte[81920];
                long read = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, n), cancellationToken).ConfigureAwait(false);
                    read += n;
                    if (total > 0)
                        progress?.Report(Math.Min(1.0, (double)read / total));
                }
            }

            using (var archive = ZipFile.OpenRead(zipPath))
            {
                var entry = archive.Entries.FirstOrDefault(e =>
                    e.FullName.EndsWith("/bin/ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ||
                    e.FullName.Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("The FFmpeg download does not contain ffmpeg.exe.");
                entry.ExtractToFile(tempExe, overwrite: true);
            }

            if (new FileInfo(tempExe).Length < MinFfmpegBytes || !await RunsAsync(tempExe, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("The downloaded ffmpeg.exe does not run.");

            File.Move(tempExe, InstalledPath, overwrite: true);
            VideoRecorder.ResetFfmpegCache();
        }
        finally
        {
            TryDelete(zipPath);
            TryDelete(tempExe);
        }
    }

    public static bool Remove()
    {
        try
        {
            if (Directory.Exists(InstallDirectory))
                Directory.Delete(InstallDirectory, recursive: true);
            VideoRecorder.ResetFfmpegCache();
            return true;
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("ffmpeg.runtime.remove", $"Failed to remove FFmpeg: {ex.Message}", ex);
            return false;
        }
    }

    private static async Task<string> ResolveZipUrlAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Http.GetAsync(LatestReleaseApi, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (doc.RootElement.TryGetProperty("assets", out var assets))
                {
                    foreach (var asset in assets.EnumerateArray())
                    {
                        var name = asset.TryGetProperty("name", out var n) ? n.GetString() : null;
                        var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                        if (name is not null && url is not null &&
                            name.EndsWith("essentials_build.zip", StringComparison.OrdinalIgnoreCase))
                        {
                            return url;
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AppDiagnostics.LogWarning("ffmpeg.runtime.resolve", $"Could not look up the latest FFmpeg build: {ex.Message}", ex);
        }

        return FallbackZipUrl;
    }

    private static async Task<bool> RunsAsync(string exePath, CancellationToken cancellationToken)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(exePath, "-hide_banner -version")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (process is null)
                return false;

            var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            AppDiagnostics.LogWarning("ffmpeg.runtime.verify", $"FFmpeg check failed: {ex.Message}", ex);
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch { }
    }
}
