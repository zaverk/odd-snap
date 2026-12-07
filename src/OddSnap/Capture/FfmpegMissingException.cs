using System.IO;

namespace OddSnap.Capture;

/// <summary>Video recording needs FFmpeg, which is installed separately from Settings -> Recording.</summary>
public sealed class FfmpegMissingException : FileNotFoundException
{
    public FfmpegMissingException()
        : base("FFmpeg is not installed. Install it in Settings -> Recording.")
    {
    }
}
