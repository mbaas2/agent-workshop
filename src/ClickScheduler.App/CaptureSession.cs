using System.Windows.Forms;

namespace ClickScheduler.App;

// Coordinates the "Ziel wählen" flow: hide the app so it does not obscure or
// get accidentally targeted, run the capture overlay modally, then restore
// the app regardless of whether the user confirmed or cancelled.
public sealed class CaptureSession
{
    public ClickScheduler.Core.TargetSelector? Capture(Form appWindow)
    {
        appWindow.Hide();
        try
        {
            using var overlay = new CaptureOverlayForm();
            overlay.ShowDialog();
            return overlay.CapturedTarget;
        }
        finally
        {
            appWindow.Show();
        }
    }
}
