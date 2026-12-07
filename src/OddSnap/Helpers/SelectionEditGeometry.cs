using System.Drawing;

namespace OddSnap.Helpers;

/// <summary>
/// Pure geometry for the "edit the selection before capturing" state of the capture overlay:
/// hit-testing the eight resize handles, resizing/moving the selection, and placing the
/// toolbar next to it. Kept free of WinForms so it can be unit tested.
/// </summary>
public static class SelectionEditGeometry
{
    public const int None = -1;
    public const int TopLeft = 0;
    public const int Top = 1;
    public const int TopRight = 2;
    public const int Right = 3;
    public const int BottomRight = 4;
    public const int Bottom = 5;
    public const int BottomLeft = 6;
    public const int Left = 7;
    public const int Move = 8;

    /// <summary>Smallest width/height a resize can shrink the selection to.</summary>
    public const int MinSize = 4;

    /// <summary>Centre points of the eight handles, indexed by handle id (0..7).</summary>
    public static Point[] GetHandlePoints(Rectangle selection)
    {
        int l = selection.Left;
        int t = selection.Top;
        int r = selection.Right - 1;
        int b = selection.Bottom - 1;
        int cx = l + (r - l) / 2;
        int cy = t + (b - t) / 2;
        return
        [
            new Point(l, t),
            new Point(cx, t),
            new Point(r, t),
            new Point(r, cy),
            new Point(r, b),
            new Point(cx, b),
            new Point(l, b),
            new Point(l, cy),
        ];
    }

    /// <summary>
    /// Returns the handle under <paramref name="point"/>: a corner, an edge (anywhere along it,
    /// not just at its middle handle), <see cref="Move"/> for the inside when
    /// <paramref name="allowMove"/> is set, or <see cref="None"/>.
    /// </summary>
    public static int HitTest(Rectangle selection, Point point, int tolerance, bool allowMove)
    {
        if (selection.Width <= 0 || selection.Height <= 0)
            return None;

        tolerance = Math.Max(1, tolerance);
        int l = selection.Left;
        int t = selection.Top;
        int r = selection.Right - 1;
        int b = selection.Bottom - 1;

        bool nearLeft = Math.Abs(point.X - l) <= tolerance;
        bool nearRight = Math.Abs(point.X - r) <= tolerance;
        bool nearTop = Math.Abs(point.Y - t) <= tolerance;
        bool nearBottom = Math.Abs(point.Y - b) <= tolerance;
        bool withinX = point.X >= l - tolerance && point.X <= r + tolerance;
        bool withinY = point.Y >= t - tolerance && point.Y <= b + tolerance;

        // On a tiny selection both edges are "near": prefer the closer one.
        if (nearLeft && nearRight)
        {
            nearLeft = Math.Abs(point.X - l) <= Math.Abs(point.X - r);
            nearRight = !nearLeft;
        }
        if (nearTop && nearBottom)
        {
            nearTop = Math.Abs(point.Y - t) <= Math.Abs(point.Y - b);
            nearBottom = !nearTop;
        }

        if (nearTop && nearLeft) return TopLeft;
        if (nearTop && nearRight) return TopRight;
        if (nearBottom && nearRight) return BottomRight;
        if (nearBottom && nearLeft) return BottomLeft;
        if (nearTop && withinX) return Top;
        if (nearBottom && withinX) return Bottom;
        if (nearLeft && withinY) return Left;
        if (nearRight && withinY) return Right;

        if (allowMove && selection.Contains(point))
            return Move;

        return None;
    }

    /// <summary>
    /// For a point outside the selection, the edge or corner a drag from there resizes:
    /// left of the selection is the left edge, above-left is the top-left corner, and so on.
    /// Returns <see cref="None"/> inside the selection.
    /// </summary>
    public static int HitTestOutside(Rectangle selection, Point point)
    {
        if (selection.Width <= 0 || selection.Height <= 0)
            return None;

        bool left = point.X < selection.Left;
        bool right = point.X >= selection.Right;
        bool top = point.Y < selection.Top;
        bool bottom = point.Y >= selection.Bottom;

        if (top && left) return TopLeft;
        if (top && right) return TopRight;
        if (bottom && right) return BottomRight;
        if (bottom && left) return BottomLeft;
        if (top) return Top;
        if (bottom) return Bottom;
        if (left) return Left;
        if (right) return Right;
        return None;
    }

    /// <summary>
    /// Like <see cref="HitTest"/> but only the eight handle squares count (no edges, no inside),
    /// so drawing tools can start a stroke right next to the selection frame.
    /// </summary>
    public static int HitTestHandles(Rectangle selection, Point point, int tolerance)
    {
        if (selection.Width <= 0 || selection.Height <= 0)
            return None;

        tolerance = Math.Max(1, tolerance);
        var handles = GetHandlePoints(selection);
        int best = None;
        long bestDistance = long.MaxValue;
        for (int i = 0; i < handles.Length; i++)
        {
            int dx = point.X - handles[i].X;
            int dy = point.Y - handles[i].Y;
            if (Math.Abs(dx) > tolerance || Math.Abs(dy) > tolerance)
                continue;

            long distance = (long)dx * dx + (long)dy * dy;
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>
    /// Applies a drag of (<paramref name="dx"/>, <paramref name="dy"/>) on <paramref name="handle"/>
    /// to <paramref name="original"/>. Moving keeps the size and stays inside <paramref name="bounds"/>;
    /// resizing never goes below <see cref="MinSize"/> and is clipped to <paramref name="bounds"/>.
    /// Dragging an edge past the opposite one flips the selection, like any Windows resize.
    /// </summary>
    public static Rectangle Adjust(Rectangle original, int handle, int dx, int dy, Rectangle bounds)
    {
        if (handle == Move)
        {
            int w = Math.Min(original.Width, bounds.Width);
            int h = Math.Min(original.Height, bounds.Height);
            int x = Math.Clamp(original.X + dx, bounds.Left, bounds.Right - w);
            int y = Math.Clamp(original.Y + dy, bounds.Top, bounds.Bottom - h);
            return new Rectangle(x, y, w, h);
        }

        int left = original.Left;
        int top = original.Top;
        int right = original.Right;
        int bottom = original.Bottom;

        switch (handle)
        {
            case TopLeft: left += dx; top += dy; break;
            case Top: top += dy; break;
            case TopRight: right += dx; top += dy; break;
            case Right: right += dx; break;
            case BottomRight: right += dx; bottom += dy; break;
            case Bottom: bottom += dy; break;
            case BottomLeft: left += dx; bottom += dy; break;
            case Left: left += dx; break;
            default: return original;
        }

        left = Math.Clamp(left, bounds.Left, bounds.Right);
        right = Math.Clamp(right, bounds.Left, bounds.Right);
        top = Math.Clamp(top, bounds.Top, bounds.Bottom);
        bottom = Math.Clamp(bottom, bounds.Top, bounds.Bottom);

        var result = Rectangle.FromLTRB(
            Math.Min(left, right),
            Math.Min(top, bottom),
            Math.Max(left, right),
            Math.Max(top, bottom));

        if (result.Width < MinSize)
        {
            result.Width = MinSize;
            if (result.Right > bounds.Right)
                result.X = bounds.Right - MinSize;
        }
        if (result.Height < MinSize)
        {
            result.Height = MinSize;
            if (result.Bottom > bounds.Bottom)
                result.Y = bounds.Bottom - MinSize;
        }

        return result;
    }

    /// <summary>
    /// Places a toolbar of <paramref name="toolbarWidth"/> x <paramref name="toolbarHeight"/> next to
    /// <paramref name="selection"/>, all in the same (client) coordinates. A horizontal toolbar goes
    /// below the selection, right-aligned with it; if there is no room below it goes above, and if
    /// there is no room above either it sits inside the selection's bottom edge. A vertical toolbar
    /// does the same on the right / left side. The result always stays inside <paramref name="area"/>.
    /// </summary>
    public static Rectangle GetAnchoredToolbarRect(
        Rectangle selection,
        Rectangle area,
        int toolbarWidth,
        int toolbarHeight,
        bool vertical,
        int gap = 8,
        int padding = 8)
    {
        if (toolbarWidth <= 0 || toolbarHeight <= 0 || area.Width <= 0 || area.Height <= 0)
            return Rectangle.Empty;

        toolbarWidth = Math.Min(toolbarWidth, Math.Max(1, area.Width - padding * 2));
        toolbarHeight = Math.Min(toolbarHeight, Math.Max(1, area.Height - padding * 2));

        int minX = area.Left + padding;
        int maxX = Math.Max(minX, area.Right - padding - toolbarWidth);
        int minY = area.Top + padding;
        int maxY = Math.Max(minY, area.Bottom - padding - toolbarHeight);

        int x;
        int y;
        if (vertical)
        {
            if (selection.Right + gap + toolbarWidth <= area.Right - padding)
                x = selection.Right + gap;
            else if (selection.Left - gap - toolbarWidth >= area.Left + padding)
                x = selection.Left - gap - toolbarWidth;
            else
                x = selection.Right - gap - toolbarWidth;
            y = selection.Top;
        }
        else
        {
            if (selection.Bottom + gap + toolbarHeight <= area.Bottom - padding)
                y = selection.Bottom + gap;
            else if (selection.Top - gap - toolbarHeight >= area.Top + padding)
                y = selection.Top - gap - toolbarHeight;
            else
                y = selection.Bottom - gap - toolbarHeight;
            x = selection.Right - toolbarWidth;
        }

        return new Rectangle(
            Math.Clamp(x, minX, maxX),
            Math.Clamp(y, minY, maxY),
            toolbarWidth,
            toolbarHeight);
    }
}
