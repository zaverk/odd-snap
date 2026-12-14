using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OddSnap.Helpers;
using OddSnap.Models;

namespace OddSnap.Capture;

/// <summary>
/// Adjustable stroke width for draw / arrow / curved arrow / line / rectangle / circle,
/// remembered per tool. Changed with the mouse wheel over the canvas or the slider in the
/// color popup; a short-lived ring under the cursor shows the new width. Holding Alt while
/// drawing a rectangle or circle fills it.
/// </summary>
public sealed partial class RegionOverlayForm
{
    private readonly Dictionary<string, float> _strokeWidths = new(StringComparer.OrdinalIgnoreCase);
    private System.Windows.Forms.Timer? _strokeWidthIndicatorTimer;
    private bool _strokeWidthIndicatorVisible;
    private Rectangle _strokeWidthIndicatorBounds;

    private static readonly SolidBrush StrokeIndicatorLabelBrush = new(Color.FromArgb(200, 20, 20, 20));
    private static readonly Pen StrokeIndicatorOutlinePen = new(Color.FromArgb(200, 0, 0, 0), 1f);

    /// <summary>Tool id of the active tool when it has an adjustable width, else null.</summary>
    private string? CurrentStrokeToolId => GetStrokeToolId(_mode);

    private static string? GetStrokeToolId(CaptureMode mode) => mode switch
    {
        CaptureMode.Draw => "draw",
        CaptureMode.Arrow => "arrow",
        CaptureMode.CurvedArrow => "curvedArrow",
        CaptureMode.Line => "line",
        CaptureMode.RectShape => "rectShape",
        CaptureMode.CircleShape => "circleShape",
        _ => null
    };

    private float GetStrokeWidth(string toolId)
        => _strokeWidths.TryGetValue(toolId, out var width)
            ? width
            : StrokeWidthDefaults.ForTool(toolId) ?? StrokeWidthDefaults.Shape;

    private float CurrentStrokeWidth
        => CurrentStrokeToolId is { } id ? GetStrokeWidth(id) : StrokeWidthDefaults.Shape;

    /// <summary>Alt held while dragging a rectangle or circle fills the shape.</summary>
    private static bool IsShapeFillModifierDown => (Control.ModifierKeys & Keys.Alt) != 0;

    private void SetStrokeWidth(string toolId, float width)
    {
        width = StrokeWidthDefaults.Clamp(width);
        if (_strokeWidths.TryGetValue(toolId, out var current) && current == width)
            return;
        _strokeWidths[toolId] = width;
    }

    private void ApplyStrokeWidthPreferences(Dictionary<string, float>? widths)
    {
        _strokeWidths.Clear();
        if (widths is null)
            return;

        foreach (var (toolId, width) in widths)
        {
            if (StrokeWidthDefaults.ForTool(toolId) is null || !float.IsFinite(width))
                continue;
            _strokeWidths[toolId] = StrokeWidthDefaults.Clamp(width);
        }
    }

    private Dictionary<string, float> GetStrokeWidthPreferences()
        => new(_strokeWidths, StringComparer.OrdinalIgnoreCase);

    /// <summary>Mouse wheel over the canvas with a stroke tool: one notch = 1px.</summary>
    private bool TryAdjustStrokeWidthFromWheel(int delta, Point cursor)
    {
        if (CurrentStrokeToolId is not { } toolId || delta == 0 || _isTyping)
            return false;

        float before = GetStrokeWidth(toolId);
        SetStrokeWidth(toolId, before + Math.Sign(delta));
        float after = GetStrokeWidth(toolId);

        ShowStrokeWidthIndicator(cursor);
        if (after != before)
        {
            // A drag in progress repaints with the new width right away.
            var previous = _lastLivePreviewPaintExtent;
            var extent = ComputeCurrentLivePreviewExtent();
            if (!previous.IsEmpty) Invalidate(previous);
            if (!extent.IsEmpty) Invalidate(extent);
            if (_colorPickerOpen)
                RefreshToolbar();
        }
        return true;
    }

    private void ShowStrokeWidthIndicator(Point cursor)
    {
        var old = _strokeWidthIndicatorBounds;
        _strokeWidthIndicatorBounds = GetStrokeWidthIndicatorBounds(cursor, CurrentStrokeWidth);
        _strokeWidthIndicatorVisible = true;
        if (!old.IsEmpty)
            Invalidate(old);
        Invalidate(_strokeWidthIndicatorBounds);

        _strokeWidthIndicatorTimer ??= CreateStrokeWidthIndicatorTimer();
        _strokeWidthIndicatorTimer.Stop();
        _strokeWidthIndicatorTimer.Start();
    }

    private System.Windows.Forms.Timer CreateStrokeWidthIndicatorTimer()
    {
        var timer = new System.Windows.Forms.Timer { Interval = 900 };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            HideStrokeWidthIndicator();
        };
        Disposed += (_, _) => timer.Dispose();
        return timer;
    }

    private void HideStrokeWidthIndicator()
    {
        if (!_strokeWidthIndicatorVisible)
            return;
        _strokeWidthIndicatorVisible = false;
        if (!_strokeWidthIndicatorBounds.IsEmpty && !IsDisposed)
            Invalidate(_strokeWidthIndicatorBounds);
        _strokeWidthIndicatorBounds = Rectangle.Empty;
    }

    private Rectangle GetStrokeWidthIndicatorBounds(Point cursor, float width)
    {
        int ring = (int)Math.Ceiling(Math.Max(width, 6f)) + 8;
        var labelSize = TextRenderer.MeasureText(GetStrokeWidthLabel(width), _readoutFont, Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        int labelW = labelSize.Width + 12;
        int labelH = labelSize.Height + 6;
        var ringRect = new Rectangle(cursor.X - ring / 2, cursor.Y - ring / 2, ring, ring);
        var labelRect = new Rectangle(cursor.X + ring / 2 + 6, cursor.Y - labelH / 2, labelW, labelH);
        return Rectangle.Inflate(Rectangle.Union(ringRect, labelRect), 4, 4);
    }

    private static string GetStrokeWidthLabel(float width) => $"{width:0.#} px";

    private void PaintStrokeWidthIndicator(Graphics g)
    {
        if (!_strokeWidthIndicatorVisible || _strokeWidthIndicatorBounds.IsEmpty)
            return;

        float width = CurrentStrokeWidth;
        var b = Rectangle.Inflate(_strokeWidthIndicatorBounds, -4, -4);
        int ring = (int)Math.Ceiling(Math.Max(width, 6f)) + 8;
        var center = new PointF(b.X + ring / 2f, b.Y + b.Height / 2f);

        var oldSmoothing = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // A dot exactly as thick as the stroke will be, in the current color, with an outline
        // so it stays visible on any background.
        var dot = new RectangleF(center.X - width / 2f, center.Y - width / 2f, width, width);
        g.FillEllipse(SketchRenderer.GetToolColorBrush(_toolColor), dot);
        g.DrawEllipse(StrokeIndicatorOutlinePen, RectangleF.Inflate(dot, 0.5f, 0.5f));

        string text = GetStrokeWidthLabel(width);
        var labelSize = TextRenderer.MeasureText(text, _readoutFont, Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        var label = new Rectangle(b.X + ring + 6, (int)(center.Y - (labelSize.Height + 6) / 2f),
            labelSize.Width + 12, labelSize.Height + 6);
        using (var path = WindowsDockRenderer.RoundedRect(label, 4f))
            g.FillPath(StrokeIndicatorLabelBrush, path);
        TextRenderer.DrawText(g, text, _readoutFont, label, Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

        g.SmoothingMode = oldSmoothing;
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_SYSKEYDOWN = 0x0104;
        const int WM_SYSKEYUP = 0x0105;
        const int WM_SYSCOMMAND = 0x0112;
        const int SC_KEYMENU = 0xF100;
        const int VK_MENU = 0x12;

        // Alt on its own is the "fill shape" modifier here: repaint the shape being dragged and
        // keep Windows from entering menu mode (which would swallow the next click or key).
        if ((m.Msg == WM_SYSKEYDOWN || m.Msg == WM_SYSKEYUP) && (int)(long)m.WParam == VK_MENU)
        {
            OnShapeFillModifierChanged();
            return;
        }
        if (m.Msg == WM_SYSCOMMAND && ((int)(long)m.WParam & 0xFFF0) == SC_KEYMENU)
            return;

        base.WndProc(ref m);
    }

    private void OnShapeFillModifierChanged()
    {
        // Alt turns a blur inside out: everything but the dragged area is blurred.
        if (_isBlurring && _mode == CaptureMode.Blur)
        {
            Invalidate(ClientRectangle);
            return;
        }

        if (!_isRectShapeDragging && !_isCircleShapeDragging)
            return;

        var extent = ComputeCurrentLivePreviewExtent();
        if (!extent.IsEmpty)
            Invalidate(extent);
    }

    /// <summary>How far past its geometry a stroke of the active tool can paint (stroke, head, shadow).</summary>
    private int CurrentStrokePaintPad()
        => _mode switch
        {
            CaptureMode.Arrow or CaptureMode.CurvedArrow => GetArrowPaintPad(CurrentStrokeWidth),
            CaptureMode.Draw or CaptureMode.Line or CaptureMode.RectShape or CaptureMode.CircleShape
                => (int)Math.Ceiling(CurrentStrokeWidth) + 6,
            _ => 0
        };

    private static int GetArrowPaintPad(float width)
        => (int)Math.Ceiling(width * 4f) + 12; // arrowhead grows with the line

    private static int GetStrokePaintPad(float width) => (int)Math.Ceiling(width) + 6;
}
