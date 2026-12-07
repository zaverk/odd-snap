using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OddSnap.Helpers;
using OddSnap.Models;

namespace OddSnap.Capture;

/// <summary>
/// "Edit the selection before capturing": after a rectangle selection is drawn the overlay
/// stays open instead of capturing at once. The selection keeps resize handles and can be
/// moved, the toolbar docks next to it, annotation tools draw on the frozen screen, and the
/// capture happens on the toolbar's confirm button, Enter, or a double-click inside it.
/// </summary>
public sealed partial class RegionOverlayForm
{
    private static readonly SolidBrush RegionEditDimBrush = new(Color.FromArgb(120, 0, 0, 0));
    private static readonly SolidBrush RegionEditLabelBrush = new(Color.FromArgb(200, 20, 20, 20));
    private static readonly SolidBrush RegionEditLabelTextBrush = new(Color.FromArgb(245, 255, 255, 255));

    private bool _regionEditing;
    private bool _isRegionAdjusting;
    private int _regionAdjustHandle = SelectionEditGeometry.None;
    private Point _regionAdjustStart;
    private Rectangle _regionAdjustOriginal;

    /// <summary>
    /// When set, finishing a rectangle selection enters the edit state instead of capturing
    /// immediately.
    /// </summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool EditSelectionBeforeCapture { get; set; } = true;

    /// <summary>True while a selection is shown with handles and waits for confirmation.</summary>
    internal bool IsRegionEditing => _regionEditing;

    /// <summary>How the user finished the last capture: Enter uploads, Ctrl+C copies.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public CaptureFinishIntent FinishIntent { get; private set; } = CaptureFinishIntent.Default;

    private int ConfirmButtonIndex => _regionEditing ? BtnCount - 3 : -1;

    private static int RegionHandleTolerance => Math.Max(4, UiChrome.ScaleInt(WindowsHandleRenderer.HitSize) / 2);

    private Rectangle OverlayClientBounds => new(0, 0, _bmpW, _bmpH);

    private void EnterRegionEditing(Rectangle selection)
    {
        selection = Rectangle.Intersect(selection, OverlayClientBounds);
        if (selection.Width <= 2 || selection.Height <= 2)
        {
            _hasSelection = false;
            Invalidate();
            QueueToolbarReady();
            return;
        }

        CloseCaptureMagnifier();
        ResetAutoDetectUpdateQueue();
        _autoDetectRect = Rectangle.Empty;
        _autoDetectActive = false;
        _clickAutoDetectRect = Rectangle.Empty;
        _isSelecting = false;
        _selectionRect = selection;
        _hasSelection = true;
        _regionEditing = true;
        _isRegionAdjusting = false;
        _regionAdjustHandle = SelectionEditGeometry.None;
        SelectDefaultRegionEditTool();

        // The outside of the selection is dimmed now, so the whole surface changes.
        Invalidate();
        RefreshToolbar();
        QueueToolbarReady();
    }

    /// <summary>
    /// A finished selection is ready to annotate: the arrow tool replaces the selection tool
    /// (when the arrow is enabled), so a drag inside the selection draws an arrow at once.
    /// </summary>
    private void SelectDefaultRegionEditTool()
    {
        if (_mode is not (CaptureMode.Rectangle or CaptureMode.Center))
            return;

        var arrow = _visibleTools.FirstOrDefault(t => t.Mode == CaptureMode.Arrow);
        if (arrow is not null)
            SetTool(arrow);
    }

    /// <summary>Leaves the edit state without capturing (a new selection is about to start).</summary>
    private void ExitRegionEditing()
    {
        if (!_regionEditing)
            return;

        _regionEditing = false;
        _isRegionAdjusting = false;
        _regionAdjustHandle = SelectionEditGeometry.None;
        _hasSelection = false;
        _selectionRect = Rectangle.Empty;
        _lastSelectionRect = Rectangle.Empty;
        Invalidate();
        RefreshToolbar();
    }

    /// <summary>Captures the edited selection (with every annotation drawn so far).</summary>
    private void ConfirmRegionEditing(CaptureFinishIntent intent = CaptureFinishIntent.Default)
    {
        if (!_regionEditing || _cancelRequested)
            return;

        if (_isTyping)
            CommitText();

        CancelActivePointerInteraction();
        _isRegionAdjusting = false;
        _regionAdjustHandle = SelectionEditGeometry.None;

        var selection = Rectangle.Intersect(_selectionRect, OverlayClientBounds);
        if (selection.Width <= 2 || selection.Height <= 2)
            return;

        FinishIntent = intent;
        RegionSelected?.Invoke(selection);
    }

    /// <summary>
    /// Switching to a capture tool that works on a region (OCR, QR scan, sticker, upscale)
    /// while a selection is being edited runs that tool on the selection right away.
    /// </summary>
    private bool TryRunCaptureToolOnEditedRegion(CaptureMode mode)
    {
        if (!_regionEditing)
            return false;

        Action<Rectangle>? handler = mode switch
        {
            CaptureMode.Ocr => OcrRegionSelected,
            CaptureMode.Scan => ScanRegionSelected,
            CaptureMode.Sticker => StickerRegionSelected,
            CaptureMode.Upscale => UpscaleRegionSelected,
            _ => null
        };
        if (handler is null)
            return false;

        var selection = Rectangle.Intersect(_selectionRect, OverlayClientBounds);
        if (selection.Width <= 2 || selection.Height <= 2)
            return false;

        if (_isTyping)
            CommitText();
        CancelActivePointerInteraction();
        handler(selection);
        return true;
    }

    /// <summary>Whether switching to <paramref name="mode"/> keeps the edited selection.</summary>
    private static bool KeepsEditedRegion(CaptureMode mode)
        => mode == CaptureMode.Rectangle
           || (ToolDef.IsAnnotationTool(mode) && mode != CaptureMode.CutOut);

    private int GetRegionEditHandleAt(Point p)
    {
        if (!_regionEditing)
            return SelectionEditGeometry.None;

        // With the selection tool the whole frame resizes and the inside moves; with a
        // drawing tool only the handles do, so strokes can start next to the frame.
        int handle = _mode == CaptureMode.Rectangle
            ? SelectionEditGeometry.HitTest(_selectionRect, p, RegionHandleTolerance, allowMove: true)
            : SelectionEditGeometry.HitTestHandles(_selectionRect, p, RegionHandleTolerance);

        // Anywhere outside the selection resizes the nearest edge or corner (left of it
        // stretches the left edge), so a drag there never starts a new selection.
        if (handle != SelectionEditGeometry.None)
            return handle;
        return IsPointInOverlayUi(p)
            ? SelectionEditGeometry.None
            : SelectionEditGeometry.HitTestOutside(_selectionRect, p);
    }

    private bool TryBeginRegionAdjust(Point p)
    {
        int handle = GetRegionEditHandleAt(p);
        if (handle == SelectionEditGeometry.None)
            return false;

        CloseCaptureMagnifier();
        ClearCrosshairGuides();
        _isRegionAdjusting = true;
        _regionAdjustHandle = handle;
        _regionAdjustStart = p;
        _regionAdjustOriginal = _selectionRect;
        return true;
    }

    private void UpdateRegionAdjust(Point p)
    {
        if (!_isRegionAdjusting)
            return;

        var next = SelectionEditGeometry.Adjust(
            _regionAdjustOriginal,
            _regionAdjustHandle,
            p.X - _regionAdjustStart.X,
            p.Y - _regionAdjustStart.Y,
            OverlayClientBounds);
        if (next == _selectionRect)
            return;

        // The toolbar would sit in the way while the selection changes; it comes back,
        // re-docked to the new selection, when the drag ends.
        if (_toolbarForm is { IsDisposed: false, Visible: true })
            HideToolbarImmediately();

        var old = _selectionRect;
        _selectionRect = next;
        InvalidateRegionEditChange(old, next);
    }

    private bool EndRegionAdjust()
    {
        if (!_isRegionAdjusting)
            return false;

        _isRegionAdjusting = false;
        _regionAdjustHandle = SelectionEditGeometry.None;
        RefreshToolbar();
        QueueToolbarReady();
        return true;
    }

    private void InvalidateRegionEditChange(Rectangle oldRect, Rectangle newRect)
    {
        // Only the band between the two rectangles changes dimming, plus the frame,
        // handles and size label around each of them.
        int pad = WindowsHandleRenderer.Size + UiChrome.ScaleInt(4);
        Invalidate(Rectangle.Union(GetRegionEditChromeBounds(oldRect, pad), GetRegionEditChromeBounds(newRect, pad)));
    }

    private Rectangle GetRegionEditChromeBounds(Rectangle selection, int pad)
    {
        var bounds = Rectangle.Inflate(selection, pad, pad);
        var label = GetRegionEditLabelRect(selection);
        if (!label.IsEmpty)
            bounds = Rectangle.Union(bounds, Rectangle.Inflate(label, 2, 2));
        return bounds;
    }

    private bool TryGetRegionEditCursor(Point p, out System.Windows.Forms.Cursor cursor)
    {
        cursor = Cursors.Default;
        int handle = _isRegionAdjusting ? _regionAdjustHandle : GetRegionEditHandleAt(p);
        if (handle == SelectionEditGeometry.None)
            return false;

        cursor = handle switch
        {
            SelectionEditGeometry.TopLeft or SelectionEditGeometry.BottomRight => Cursors.SizeNWSE,
            SelectionEditGeometry.TopRight or SelectionEditGeometry.BottomLeft => Cursors.SizeNESW,
            SelectionEditGeometry.Top or SelectionEditGeometry.Bottom => Cursors.SizeNS,
            SelectionEditGeometry.Left or SelectionEditGeometry.Right => Cursors.SizeWE,
            _ => Cursors.SizeAll
        };
        return true;
    }

    private Rectangle GetRegionEditScreenArea(IReadOnlyList<Rectangle> workingAreas)
    {
        var center = new Point(
            _virtualBounds.X + _selectionRect.X + _selectionRect.Width / 2,
            _virtualBounds.Y + _selectionRect.Y + _selectionRect.Height / 2);
        return ToolbarLayout.ResolveToolbarAnchorArea(_virtualBounds, center, _toolbarAnchorArea, workingAreas);
    }

    /// <summary>
    /// While editing, popups open toward the side of the toolbar with more room
    /// (the toolbar can sit below, above or inside the selection).
    /// </summary>
    private bool RegionEditPopupsOpenBefore(bool vertical)
    {
        var clamp = GetToolbarAnchorClientBounds();
        return vertical
            ? _toolbarRect.Left - clamp.Left > clamp.Right - _toolbarRect.Right
            : _toolbarRect.Top - clamp.Top > clamp.Bottom - _toolbarRect.Bottom;
    }

    private void PaintRegionEditDim(Graphics g)
    {
        if (!_regionEditing || _selectionRect.IsEmpty)
            return;

        var sel = _selectionRect;
        var all = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
        var oldCompositing = g.CompositingMode;
        g.CompositingMode = CompositingMode.SourceOver;
        FillIfVisible(g, Rectangle.FromLTRB(all.Left, all.Top, all.Right, sel.Top));
        FillIfVisible(g, Rectangle.FromLTRB(all.Left, sel.Bottom, all.Right, all.Bottom));
        FillIfVisible(g, Rectangle.FromLTRB(all.Left, sel.Top, sel.Left, sel.Bottom));
        FillIfVisible(g, Rectangle.FromLTRB(sel.Right, sel.Top, all.Right, sel.Bottom));
        g.CompositingMode = oldCompositing;

        static void FillIfVisible(Graphics g, Rectangle r)
        {
            if (r.Width > 0 && r.Height > 0)
                g.FillRectangle(RegionEditDimBrush, r);
        }
    }

    private void PaintRegionEditChrome(Graphics g)
    {
        if (!_regionEditing || _selectionRect.IsEmpty)
            return;

        SelectionFrameRenderer.DrawRectangle(g, _selectionRect, fill: false);

        var oldSmoothing = g.SmoothingMode;
        foreach (var point in SelectionEditGeometry.GetHandlePoints(_selectionRect))
            WindowsHandleRenderer.Paint(g, WindowsHandleRenderer.CenteredAt(point));

        var label = GetRegionEditLabelRect(_selectionRect);
        if (!label.IsEmpty)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = WindowsDockRenderer.RoundedRect(label, UiChrome.ScaleInt(4)))
                g.FillPath(RegionEditLabelBrush, path);
            TextRenderer.DrawText(
                g,
                GetRegionEditLabelText(_selectionRect),
                _readoutFont,
                label,
                RegionEditLabelTextBrush.Color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        }
        g.SmoothingMode = oldSmoothing;
    }

    private static string GetRegionEditLabelText(Rectangle selection)
        => $"{selection.Width} × {selection.Height}";

    /// <summary>Size label just above the selection's top-left corner (inside it when there is no room).</summary>
    private Rectangle GetRegionEditLabelRect(Rectangle selection)
    {
        if (selection.Width <= 2 || selection.Height <= 2)
            return Rectangle.Empty;

        var textSize = TextRenderer.MeasureText(
            GetRegionEditLabelText(selection),
            _readoutFont,
            Size.Empty,
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        int padX = UiChrome.ScaleInt(6);
        int padY = UiChrome.ScaleInt(3);
        int gap = UiChrome.ScaleInt(6);
        int w = textSize.Width + padX * 2;
        int h = textSize.Height + padY * 2;

        int x = Math.Clamp(selection.X, 2, Math.Max(2, ClientSize.Width - w - 2));
        int y = selection.Y - gap - h;
        if (y < 2)
            y = selection.Y + gap;
        return new Rectangle(x, y, w, h);
    }
}
