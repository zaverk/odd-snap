using System.Drawing;
using System.Drawing.Drawing2D;
using OddSnap.Models;

namespace OddSnap.Capture;

/// <summary>
/// Magnifier tool preview: while the tool is active a frame around the cursor marks the exact
/// area that the placed magnifier will enlarge, next to a translucent preview of the magnifier.
/// The mouse wheel changes the size of that area.
/// </summary>
public sealed partial class RegionOverlayForm
{
    private const int DefaultMagnifierSourceSize = 40;
    private const int MinMagnifierSourceSize = 20;
    private const int MaxMagnifierSourceSize = 120;
    private const int MagnifierSourceSizeStep = 10;

    private int _magnifierSourceSize = DefaultMagnifierSourceSize;

    private static readonly Pen MagnifierSourceShadowPen = new(Color.FromArgb(150, 0, 0, 0), 3f);
    private static readonly Pen MagnifierSourcePen = new(Color.FromArgb(245, 255, 255, 255), 1.5f) { DashStyle = DashStyle.Dash };

    /// <summary>The screenshot area a magnifier placed at <paramref name="cursor"/> enlarges.</summary>
    private Rectangle GetMagnifierSourceRect(Point cursor)
    {
        int size = Math.Min(_magnifierSourceSize, Math.Min(_bmpW, _bmpH));
        int x = Math.Clamp(cursor.X - size / 2, 0, Math.Max(0, _bmpW - size));
        int y = Math.Clamp(cursor.Y - size / 2, 0, Math.Max(0, _bmpH - size));
        return new Rectangle(x, y, size, size);
    }

    private bool ShouldShowMagnifierPreview(Point cursor)
        => _mode == CaptureMode.Magnifier
           && cursor != Point.Empty
           && ClientRectangle.Contains(cursor)
           && !IsPointInOverlayUi(cursor);

    private void PaintMagnifierToolPreview(Graphics g, Point cursor)
    {
        if (!ShouldShowMagnifierPreview(cursor))
            return;

        var source = GetMagnifierSourceRect(cursor);
        PaintMagnifierAt(g, CreateMagnifier(cursor));

        var oldSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        var frame = new Rectangle(source.X, source.Y, Math.Max(1, source.Width - 1), Math.Max(1, source.Height - 1));
        g.DrawRectangle(MagnifierSourceShadowPen, frame);
        g.DrawRectangle(MagnifierSourcePen, frame);
        g.SmoothingMode = oldSmoothing;
    }

    private void AdjustMagnifierSourceSize(int wheelDelta)
    {
        if (wheelDelta == 0)
            return;

        var cursor = GetLiveAnnotationCursorPoint();
        var before = GetMagnifierPreviewRect(cursor);
        _magnifierSourceSize = Math.Clamp(
            _magnifierSourceSize + Math.Sign(wheelDelta) * MagnifierSourceSizeStep,
            MinMagnifierSourceSize,
            MaxMagnifierSourceSize);
        var after = GetMagnifierPreviewRect(cursor);
        if (!before.IsEmpty) Invalidate(InflateForRepaint(before));
        if (!after.IsEmpty) Invalidate(InflateForRepaint(after));
    }
}
