using OddSnap.Services;
using OddSnap.UI;

namespace OddSnap;

public partial class App
{
    private void ShowFfmpegMissing()
    {
        ToastWindow.Show(ToastSpec.Error(
            LocalizationService.Translate("FFmpeg is needed to record video"),
            LocalizationService.Translate("Click to open Settings and install it. GIF recording works without it.")) with
        {
            ClickAction = () => ShowSettings(openRecording: true)
        });
    }
}
