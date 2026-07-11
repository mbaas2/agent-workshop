using System.Windows.Forms;

namespace ClickScheduler.App;

// The overlay closes as soon as F2 is pressed. The editor is restored while
// selector construction continues on the capture worker.
internal sealed class CaptureSession
{
    public async Task<CaptureBuildResult?> CaptureAsync(Form appWindow)
    {
        appWindow.Hide();
        try
        {
            using var overlay = new CaptureOverlayForm();
            overlay.ShowDialog();
            overlay.ReleaseInput();
            appWindow.Show();

            if (overlay.CaptureTask is not { } captureTask) return null;
            try
            {
                return await captureTask;
            }
            catch (Exception ex)
            {
                return CaptureBuildResult.Failed($"Ziel konnte nicht erfasst werden: {ex.Message}");
            }
        }
        finally
        {
            if (!appWindow.IsDisposed && !appWindow.Visible) appWindow.Show();
        }
    }
}
