using System.Drawing;

namespace OddSnap.Models;

/// <summary>Base for all annotation types stored in the undo stack.</summary>
public abstract record Annotation;

public sealed record DrawStroke(List<Point> Points, Color Color, float Width = StrokeWidthDefaults.Draw) : Annotation;
public sealed record BlurRect(Rectangle Rect) : Annotation;
public sealed record ArrowAnnotation(Point From, Point To, Color Color, float Width = StrokeWidthDefaults.Arrow) : Annotation;
public sealed record CurvedArrowAnnotation(List<Point> Points, Color Color, float Width = StrokeWidthDefaults.CurvedArrow) : Annotation;
public sealed record HighlightAnnotation(Rectangle Rect, Color Color) : Annotation;
public sealed record StepNumberAnnotation(Point Pos, int Number, Color Color) : Annotation;
public sealed record EraserFill(Rectangle Rect, Color Color) : Annotation;
public sealed record TextAnnotation(Point Pos, string Text, float FontSize, Color Color, bool Bold, bool Italic, bool Stroke, bool Shadow, bool Background, string FontFamily,
    float StrokeWidth = TextStyleDefaults.StrokeWidth, TextBackgroundStyle BackgroundStyle = TextBackgroundStyle.Fill) : Annotation;

/// <summary>How a text background is drawn.</summary>
public enum TextBackgroundStyle
{
    /// <summary>Box in the text color with white text.</summary>
    Fill,
    /// <summary>Dark translucent box behind the text.</summary>
    Dark,
    /// <summary>Light box behind the text.</summary>
    Light,
}

public static class TextStyleDefaults
{
    public const float StrokeWidth = 2f;
    public const float MinStrokeWidth = 1f;
    public const float MaxStrokeWidth = 8f;
}
public sealed record MagnifierAnnotation(Point Pos, Rectangle SrcRect) : Annotation;
public sealed record EmojiAnnotation(Point Pos, string Emoji, float Size) : Annotation;
public sealed record LineAnnotation(Point From, Point To, Color Color, float Width = StrokeWidthDefaults.Line) : Annotation;
public sealed record RulerAnnotation(Point From, Point To) : Annotation;
public sealed record RectShapeAnnotation(Rectangle Rect, Color Color, float Width = StrokeWidthDefaults.Shape, bool Filled = false) : Annotation;
public sealed record CircleShapeAnnotation(Rectangle Rect, Color Color, float Width = StrokeWidthDefaults.Shape, bool Filled = false) : Annotation;

/// <summary>Default and allowed stroke widths (px) of the tools whose width can be changed.</summary>
public static class StrokeWidthDefaults
{
    public const float Draw = 6f;
    public const float Arrow = 6f;
    public const float CurvedArrow = 6f;
    public const float Line = 3f;
    public const float Shape = 3f;
    public const float Min = 1f;
    public const float Max = 30f;

    /// <summary>Default width for a tool id, or null when the tool has no adjustable width.</summary>
    public static float? ForTool(string? toolId) => toolId switch
    {
        "draw" => Draw,
        "arrow" => Arrow,
        "curvedArrow" => CurvedArrow,
        "line" => Line,
        "rectShape" => Shape,
        "circleShape" => Shape,
        _ => null
    };

    public static float Clamp(float width)
        => float.IsFinite(width) ? Math.Clamp(MathF.Round(width), Min, Max) : Min;
}
