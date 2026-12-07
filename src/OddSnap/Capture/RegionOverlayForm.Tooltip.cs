using System.Drawing;
using System.Windows.Forms;
using OddSnap.Helpers;

namespace OddSnap.Capture;

public sealed partial class RegionOverlayForm
{
    private void UpdateToolbarTooltip(Point cursor)
    {
        if (!IsToolbarInteractive() || _flyoutOpen || _hoveredButton < 0 || _hoveredButton >= _toolbarLabels.Length)
        {
            HideToolbarTooltip();
            return;
        }

        if (_tooltipButton == _hoveredButton)
            return;

        _tooltipButton = _hoveredButton;
        _toolbarToolTip ??= new WindowsToolTip();

        var text = GetToolbarTooltipText(_hoveredButton);
        if (string.IsNullOrWhiteSpace(text))
        {
            HideToolbarTooltip();
            return;
        }

        var anchor = _toolbarButtons[_hoveredButton];
        var anchorScreen = new Rectangle(
            _virtualBounds.X + anchor.X,
            _virtualBounds.Y + anchor.Y,
            anchor.Width,
            anchor.Height);
        _toolbarToolTip.ShowNear(this, text, anchorScreen, IsBottomDock);
    }

    private string? GetToolbarTooltipText(int button)
    {
        if (button < 0 || button >= _toolbarLabels.Length)
            return null;

        var text = _toolbarLabels[button];
        if (button < _mainBarTools.Length)
        {
            var tool = _mainBarTools[button];
            var hotkey = GetCachedToolHotkey(tool.Id);
            if (hotkey.Key != 0)
                text += $"  ({HotkeyFormatter.Format(hotkey.Modifiers, hotkey.Key)})";

            // Usage hints for the adjustable tools.
            if (tool.Id is "rectShape" or "circleShape")
                text += "\n" + Services.LocalizationService.Translate("Hold Alt to fill. Scroll to change the width.");
            else if (Models.StrokeWidthDefaults.ForTool(tool.Id) is not null)
                text += "\n" + Services.LocalizationService.Translate("Scroll to change the width.");
            else if (tool.Id == "magnifier")
                text += "\n" + Services.LocalizationService.Translate("Scroll to change the magnified area.");
            else if (IsCursorTool(tool))
                text += "\n" + GetCursorToolHint();
        }
        else if (button == ConfirmButtonIndex)
        {
            text += "\n" + Services.LocalizationService.Translate("Press Ctrl+C to copy the image instead.");
        }

        return text;
    }

    private void HideToolbarTooltip()
    {
        _tooltipButton = -1;
        try { _toolbarToolTip?.Hide(); } catch { }
    }

    private bool IsToolbarInteractive()
        => !_isSelecting && _toolbarForm is { IsDisposed: false, Visible: true };
}
