using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OddSnap.Helpers;
using OddSnap.Models;

namespace OddSnap.Capture;

/// <summary>
/// Turning drawings with the round handle above the selected one. Lines, arrows and pen strokes turn their
/// points; boxes, circles, text, emoji and pictures keep an angle and are drawn turned around their middle.
/// Shift turns in steps of 15 degrees.
/// </summary>
public sealed partial class RegionOverlayForm
{
    /// <summary>The handle index <see cref="GetSelectHandle"/> returns for the turn handle.</summary>
    private const int RotateHandle = 100;
    private const float RotateSnapDegrees = 15f;

    private bool _isSelectRotating;
    private PointF _rotateCenter;
    private double _rotateStartAngle;

    /// <summary>Kept upright in its own box and drawn turned by <see cref="Annotation.Rotation"/>.</summary>
    private static bool TurnsAsBox(Annotation drawing) =>
        drawing is RectShapeAnnotation or CircleShapeAnnotation or ImageAnnotation or TextAnnotation or EmojiAnnotation;

    /// <summary>Turned by moving its points.</summary>
    private static bool TurnsByPoints(Annotation drawing) =>
        drawing is ArrowAnnotation or CurvedArrowAnnotation or LineAnnotation or DrawStroke;

    private static bool CanRotate(Annotation drawing) => TurnsAsBox(drawing) || TurnsByPoints(drawing);

    private static bool IsTurned(Annotation drawing) => drawing.Rotation != 0f && TurnsAsBox(drawing);

    private static PointF Middle(RectangleF rect) => new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f);

    internal static PointF Turn(PointF p, PointF center, float degrees)
    {
        if (degrees == 0f)
            return p;
        double radians = degrees * Math.PI / 180d, cos = Math.Cos(radians), sin = Math.Sin(radians);
        double x = p.X - center.X, y = p.Y - center.Y;
        return new PointF((float)(center.X + x * cos - y * sin), (float)(center.Y + x * sin + y * cos));
    }

    private static Point TurnPoint(Point p, PointF center, float degrees) => Point.Round(Turn(p, center, degrees));

    /// <summary>The smallest upright box around a box turned around its middle.</summary>
    internal static Rectangle TurnedBounds(Rectangle rect, float degrees)
    {
        var center = Middle(rect);
        PointF[] corners = [new(rect.Left, rect.Top), new(rect.Right, rect.Top), new(rect.Left, rect.Bottom), new(rect.Right, rect.Bottom)];
        var turned = corners.Select(corner => Turn(corner, center, degrees)).ToArray();
        return Rectangle.FromLTRB(
            (int)Math.Floor(turned.Min(p => p.X)), (int)Math.Floor(turned.Min(p => p.Y)),
            (int)Math.Ceiling(turned.Max(p => p.X)), (int)Math.Ceiling(turned.Max(p => p.Y)));
    }

    /// <summary>A point in the drawing's own upright frame, for testing and resizing turned boxes.</summary>
    private Point ToUpright(Annotation drawing, Point p) =>
        IsTurned(drawing) ? TurnPoint(p, Middle(GetUnturnedBounds(drawing)), -drawing.Rotation) : p;

    internal static float NormalizeDegrees(float degrees)
    {
        degrees %= 360f;
        if (degrees > 180f) degrees -= 360f;
        if (degrees <= -180f) degrees += 360f;
        return MathF.Abs(degrees) < 0.01f ? 0f : degrees;
    }

    /// <summary>Paints a turned box drawing by turning the canvas around its middle.</summary>
    private void RenderTurned(Graphics g, Annotation drawing, Action<Graphics, Annotation> render)
    {
        var center = Middle(GetUnturnedBounds(drawing));
        var state = g.Save();
        try
        {
            g.TranslateTransform(center.X, center.Y);
            g.RotateTransform(drawing.Rotation);
            g.TranslateTransform(-center.X, -center.Y);
            render(g, drawing);
        }
        finally
        {
            g.Restore(state);
        }
    }

    /// <summary>The frame that marks a selected drawing, turned with it.</summary>
    private RectangleF GetSelectionFrame(Annotation drawing) => Rectangle.Inflate(GetUnturnedBounds(drawing), 4, 4);

    private float FrameRotation(Annotation drawing) => IsTurned(drawing) ? drawing.Rotation : 0f;

    private PointF GetRotateHandle(Annotation drawing)
    {
        var frame = GetSelectionFrame(drawing);
        var top = new PointF(frame.X + frame.Width / 2f, frame.Y - UiChrome.ScaleInt(26));
        return Turn(top, Middle(frame), FrameRotation(drawing));
    }

    private void PaintRotateHandle(Graphics g, Annotation drawing)
    {
        if (!CanRotate(drawing))
            return;

        var frame = GetSelectionFrame(drawing);
        var handle = GetRotateHandle(drawing);
        var anchor = Turn(new PointF(frame.X + frame.Width / 2f, frame.Y), Middle(frame), FrameRotation(drawing));
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shadow = new Pen(Color.FromArgb(140, 0, 0, 0), 3f))
            g.DrawLine(shadow, anchor, handle);
        using (var line = new Pen(Color.FromArgb(245, 255, 255, 255), 1.5f))
            g.DrawLine(line, anchor, handle);

        float radius = UiChrome.ScaleFloat(6.5f);
        var dot = new RectangleF(handle.X - radius, handle.Y - radius, radius * 2, radius * 2);
        g.FillEllipse(SketchRenderer.GetToolColorBrush(Color.White), dot);
        using (var ring = new Pen(UiChrome.SystemAccent, 2f))
            g.DrawEllipse(ring, dot);
        // A small turning arrow inside, so it reads as "rotate".
        var arc = RectangleF.Inflate(dot, -radius * 0.45f, -radius * 0.45f);
        using (var turn = new Pen(UiChrome.SystemAccent, 1.4f) { EndCap = LineCap.ArrowAnchor })
            g.DrawArc(turn, arc, -60, 270);
        g.Restore(state);
    }

    private bool IsOnRotateHandle(Annotation drawing, Point p) =>
        CanRotate(drawing) && WindowsHandleRenderer.HitRect(Point.Round(GetRotateHandle(drawing))).Contains(p);

    private Rectangle GetRotateHandleExtent(Annotation drawing)
    {
        if (!CanRotate(drawing))
            return Rectangle.Empty;
        var handle = Point.Round(GetRotateHandle(drawing));
        return Rectangle.Inflate(new Rectangle(handle, Size.Empty), UiChrome.ScaleInt(16), UiChrome.ScaleInt(16));
    }

    private void BeginRotating(Annotation drawing, Point p)
    {
        _isSelectRotating = true;
        _rotateCenter = Middle(TurnsAsBox(drawing) ? GetUnturnedBounds(drawing) : GetAnnotationBounds(drawing));
        _rotateStartAngle = Math.Atan2(p.Y - _rotateCenter.Y, p.X - _rotateCenter.X);
    }

    /// <summary>The drawing turned so far: by the angle the pointer moved around the middle.</summary>
    private Annotation RotateTo(Annotation original, Point p)
    {
        double angle = Math.Atan2(p.Y - _rotateCenter.Y, p.X - _rotateCenter.X);
        float delta = (float)((angle - _rotateStartAngle) * 180d / Math.PI);
        bool snap = (ModifierKeys & Keys.Shift) != 0;

        if (TurnsAsBox(original))
        {
            float rotation = original.Rotation + delta;
            if (snap)
                rotation = MathF.Round(rotation / RotateSnapDegrees) * RotateSnapDegrees;
            return original with { Rotation = NormalizeDegrees(rotation) };
        }

        if (snap)
            delta = MathF.Round(delta / RotateSnapDegrees) * RotateSnapDegrees;
        if (MathF.Abs(delta) < 0.01f)
            return original;

        var center = _rotateCenter;
        Point At(Point point) => TurnPoint(point, center, delta);
        return original switch
        {
            ArrowAnnotation a => a with { From = At(a.From), To = At(a.To) },
            LineAnnotation a => a with { From = At(a.From), To = At(a.To) },
            CurvedArrowAnnotation a => a with { Points = a.Points.Select(At).ToList() },
            DrawStroke a => a with { Points = a.Points.Select(At).ToList() },
            _ => original,
        };
    }

    /// <summary>
    /// Resizes a turned box from a corner in its own upright frame, keeping the opposite corner where it is on screen.
    /// </summary>
    private Annotation ResizeTurnedFromCorner(Annotation original, Point p)
    {
        var old = _selectHandleBounds;
        var center = Middle(old);
        float rotation = original.Rotation;
        var local = Turn(p, center, -rotation);
        var start = Turn(_selectDragStart, center, -rotation);
        float dx = local.X - start.X, dy = local.Y - start.Y;

        bool left = _selectResizeHandle is 0 or 2, top = _selectResizeHandle is 0 or 1;
        int width = Math.Max(6, (int)Math.Round(old.Width + (left ? -dx : dx)));
        int height = Math.Max(6, (int)Math.Round(old.Height + (top ? -dy : dy)));
        if ((ModifierKeys & Keys.Shift) != 0 || original is ImageAnnotation or EmojiAnnotation or TextAnnotation)
        {
            double scale = Math.Max((double)width / old.Width, (double)height / old.Height);
            width = Math.Max(1, (int)Math.Round(old.Width * scale));
            height = Math.Max(1, (int)Math.Round(old.Height * scale));
        }

        var next = new Rectangle(left ? old.Right - width : old.X, top ? old.Bottom - height : old.Y, width, height);
        var resized = ScaleAnnotation(original, old, next);

        // In the upright frame the opposite corner stayed put, but the middle moved; put that corner back on screen.
        PointF oppositeOld = new(left ? old.Right : old.Left, top ? old.Bottom : old.Top);
        PointF oppositeNew = new(left ? next.Right : next.Left, top ? next.Bottom : next.Top);
        var before = Turn(oppositeOld, center, rotation);
        var after = Turn(oppositeNew, Middle(GetUnturnedBounds(resized)), rotation);
        int shiftX = (int)Math.Round(before.X - after.X), shiftY = (int)Math.Round(before.Y - after.Y);
        return shiftX == 0 && shiftY == 0 ? resized : MoveAnnotation(resized, shiftX, shiftY);
    }
}
