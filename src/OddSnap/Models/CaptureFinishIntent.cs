namespace OddSnap.Models;

/// <summary>How the user finished a capture, when it overrides the After capture settings.</summary>
public enum CaptureFinishIntent
{
    /// <summary>Follow the After capture settings.</summary>
    Default,

    /// <summary>Copy the image to the clipboard (Ctrl+C) and skip uploading.</summary>
    Copy,

    /// <summary>Upload the image and copy its link (Enter). Copies the image when uploading is not set up.</summary>
    Upload
}
