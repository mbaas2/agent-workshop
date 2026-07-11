using System.Drawing;
using System.Windows.Forms;

namespace ClickScheduler.App;

// The UI thread paints immutable snapshots only. FromPoint, provider property
// reads and selector construction stay on the serial capture worker because a
// target application's UI Automation provider can block for several seconds.
public sealed class CaptureOverlayForm : Form
{
    private const int PollIntervalMs = 50;
    private static readonly Color TransparentKey = Color.FromArgb(255, 1, 2, 3);

    private readonly SerialWorker<CaptureAutomationService> _automation =
        new(() => new CaptureAutomationService());
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly KeyboardHook _hook;
    private CaptureHighlight? _highlighted;
    private string _status = string.Empty;
    private bool _pollPending;
    private bool _capturePending;
    private bool _inputReleased;
    private bool _workerDisposed;
    private int _keyDispatchPending;

    internal Task<CaptureBuildResult>? CaptureTask { get; private set; }

    public CaptureOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = SystemInformation.VirtualScreen;
        TopMost = true;
        ShowInTaskbar = false;
        BackColor = TransparentKey;
        TransparencyKey = TransparentKey;
        DoubleBuffered = true;

        _pollTimer = new System.Windows.Forms.Timer { Interval = PollIntervalMs };
        _pollTimer.Tick += (_, _) => UpdateHighlight();

        _hook = new KeyboardHook();
        _hook.KeyDown += OnKeyDown;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= NativeMethods.WsExLayered | NativeMethods.WsExTransparent | NativeMethods.WsExToolWindow;
            return cp;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        _pollTimer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_highlighted is { } highlighted)
        {
            var rect = highlighted.Rectangle;
            var localRect = new Rectangle(rect.X - Bounds.X, rect.Y - Bounds.Y, rect.Width, rect.Height);

            using var pen = new Pen(Color.Red, 2);
            e.Graphics.DrawRectangle(pen, localRect);

            var captionSize = e.Graphics.MeasureString(highlighted.Caption, Font);
            var captionOrigin = new PointF(localRect.X, Math.Max(0, localRect.Y - captionSize.Height));
            DrawCaption(e.Graphics, highlighted.Caption, captionOrigin, captionSize, Font);
        }

        if (!string.IsNullOrEmpty(_status))
        {
            var statusSize = e.Graphics.MeasureString(_status, Font);
            var statusOrigin = new PointF((ClientSize.Width - statusSize.Width) / 2, 20);
            DrawCaption(e.Graphics, _status, statusOrigin, statusSize, Font);
        }
    }

    private static void DrawCaption(Graphics graphics, string text, PointF origin, SizeF size, Font font)
    {
        using var backgroundBrush = new SolidBrush(Color.FromArgb(220, Color.Black));
        graphics.FillRectangle(backgroundBrush, origin.X, origin.Y, size.Width, size.Height);
        using var textBrush = new SolidBrush(Color.White);
        graphics.DrawString(text, font, textBrush, origin);
    }

    private async void UpdateHighlight()
    {
        if (_pollPending) return;
        _pollPending = true;

        try
        {
            NativeMethods.GetCursorPos(out var cursor);
            var highlighted = await _automation.Enqueue(service =>
                service.FindAt(new Point(cursor.X, cursor.Y), Handle));
            if (IsDisposed || Equals(highlighted, _highlighted)) return;

            _highlighted = highlighted;
            _status = string.Empty;
            Invalidate();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _status = $"Zielsuche fehlgeschlagen: {ex.Message}";
                Invalidate();
            }
        }
        finally
        {
            _pollPending = false;
        }
    }

    private void OnKeyDown(Keys key)
    {
        if (key is not (Keys.F2 or Keys.Escape)) return;
        if (Interlocked.Exchange(ref _keyDispatchPending, 1) != 0) return;

        try
        {
            BeginInvoke(new Action(() =>
            {
                Interlocked.Exchange(ref _keyDispatchPending, 0);
                HandleKey(key);
            }));
        }
        catch (InvalidOperationException)
        {
            Interlocked.Exchange(ref _keyDispatchPending, 0);
        }
    }

    private void HandleKey(Keys key)
    {
        if (key == Keys.Escape)
        {
            _pollTimer.Stop();
            Close();
            return;
        }

        if (_capturePending) return;
        _capturePending = true;

        _pollTimer.Stop();
        CaptureTask = _automation.Enqueue(service => service.BuildTarget());
        Close();
    }

    internal void ReleaseInput()
    {
        if (_inputReleased) return;
        _inputReleased = true;
        _pollTimer.Stop();
        _hook.KeyDown -= OnKeyDown;
        _hook.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseInput();
            _pollTimer.Dispose();
            if (!_workerDisposed)
            {
                _workerDisposed = true;
                _ = DisposeAutomationAsync();
            }
        }

        base.Dispose(disposing);
    }

    private async Task DisposeAutomationAsync()
    {
        try
        {
            await _automation.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}
