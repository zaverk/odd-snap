using System.Drawing;
using System.Drawing.Drawing2D;
using OddSnap.Models;

namespace OddSnap.Capture;

/// <summary>
/// The toolbar's cursor button: the screen is captured without the cursor and the cursor is
/// kept as a separate image, so the cursor can be drawn into the frozen screen or taken out
/// again while the overlay is open. Drawing it into the screenshot itself keeps every tool
/// (blur, magnifier, color picker, the final render) seeing what the capture will contain.
/// </summary>
public sealed partial class RegionOverlayForm
{
    private Bitmap? _cursorImage;
    private Point _cursorImageLocation;
    private Bitmap? _cursorUnderlay; // the screen pixels the drawn cursor covers
    private Rectangle _cursorUnderlayRect;
    private bool _cursorShown;

    /// <summary>Raised when the toolbar button turns the captured cursor on or off.</summary>
    public event Action<bool>? ShowCursorChanged;

    private const string CursorToolId = "cursor";

    private static bool IsCursorTool(ToolDef tool) =>
        string.Equals(tool.Id, CursorToolId, StringComparison.OrdinalIgnoreCase);

    /// <summary>The screenshot the cursor pixels belong to. A cut out replaces it; undoing brings it back.</summary>
    private Bitmap? _cursorScreenshot;

    private bool CursorPixelsEditable => _cursorImage is not null && ReferenceEquals(_screenshot, _cursorScreenshot);

    private string GetCursorToolHint() => Services.LocalizationService.Translate(!CursorPixelsEditable
        ? "Undo the cut out to change this."
        : _cursorShown ? "The cursor is in the capture." : "The cursor is left out of the capture.");

    /// <summary>True when the toolbar offers the cursor button (a cursor was captured).</summary>
    private bool HasCursorToggle => _cursorImage is not null && EditorBounds.IsEmpty;

    /// <summary>
    /// Hands the overlay the cursor captured with the screenshot (location relative to the
    /// screenshot). The overlay owns the image from here on.
    /// </summary>
    internal void SetCapturedCursor(Bitmap? image, Point location, bool show)
    {
        _cursorImage?.Dispose();
        _cursorImage = image;
        _cursorImageLocation = location;
        _cursorShown = false;
        _cursorScreenshot = _screenshot;
        if (image is not null && show)
            DrawCursorIntoScreenshot(true);
    }

    private void ToggleCapturedCursor()
    {
        if (_cursorImage is null)
            return;

        // A cut out rebuilt the screenshot around the cursor's pixels; undo it first.
        if (!CursorPixelsEditable)
            return;

        DrawCursorIntoScreenshot(!_cursorShown);
        ShowCursorChanged?.Invoke(_cursorShown);
        HideToolbarTooltip(); // shows again with the new state on the next hover
        RefreshToolbar();
    }

    private void DrawCursorIntoScreenshot(bool show)
    {
        if (_cursorImage is null || show == _cursorShown)
            return;

        if (show)
        {
            var rect = Rectangle.Intersect(
                new Rectangle(_cursorImageLocation, _cursorImage.Size),
                new Rectangle(0, 0, _screenshot.Width, _screenshot.Height));
            if (rect.Width <= 0 || rect.Height <= 0)
                return;

            _cursorUnderlay?.Dispose();
            _cursorUnderlay = _screenshot.Clone(rect, _screenshot.PixelFormat);
            _cursorUnderlayRect = rect;
            using (var g = Graphics.FromImage(_screenshot))
            {
                g.CompositingMode = CompositingMode.SourceOver;
                g.DrawImageUnscaled(_cursorImage, _cursorImageLocation.X, _cursorImageLocation.Y);
            }
        }
        else if (_cursorUnderlay is not null)
        {
            using (var g = Graphics.FromImage(_screenshot))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_cursorUnderlay, _cursorUnderlayRect.X, _cursorUnderlayRect.Y);
            }
            _cursorUnderlay.Dispose();
            _cursorUnderlay = null;
        }

        _cursorShown = show;
        MarkCommittedAnnotationsDirty();
        // The overlay repaints from a GDI copy of the screenshot that is rebuilt only when the
        // bitmap object changes; the pixels changed in place, so drop the copy to show it now.
        _backgroundBlit.Dispose();
        var dirty = new Rectangle(_cursorImageLocation, _cursorImage.Size);
        dirty.Inflate(2, 2);
        Invalidate(dirty);
    }

    private void DisposeCapturedCursor()
    {
        _cursorImage?.Dispose();
        _cursorImage = null;
        _cursorUnderlay?.Dispose();
        _cursorUnderlay = null;
    }
}
