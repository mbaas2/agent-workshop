using System.Drawing;
using System.Windows.Forms;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
// Not `using ClickScheduler.Core;`: this file draws with System.Drawing's
// Point/Rectangle throughout, which would collide with Core's own types of
// the same name. TargetSelector is referenced fully qualified instead.

namespace ClickScheduler.App;

// A borderless, top-most, click-through overlay that highlights the element
// under the cursor while the user picks a target ("Ziel wählen"). The
// overlay is fully transparent (TransparencyKey) apart from the drawn
// highlight and caption, and WS_EX_TRANSPARENT/WS_EX_TOOLWINDOW keep it out
// of hit-testing and the taskbar/alt-tab list, so the element resolved under
// the cursor is always the control beneath the overlay, never the overlay
// itself.
public sealed class CaptureOverlayForm : Form
{
    private const int PollIntervalMs = 50;
    private static readonly Color TransparentKey = Color.FromArgb(255, 1, 2, 3);

    private readonly UIA3Automation _automation = new();
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly KeyboardHook _hook;
    private AutomationElement? _highlighted;

    public ClickScheduler.Core.TargetSelector? CapturedTarget { get; private set; }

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
        DrawBanner(e.Graphics);

        if (_highlighted is null) return;

        var rect = _highlighted.BoundingRectangle;
        var localRect = new Rectangle(rect.X - Bounds.X, rect.Y - Bounds.Y, rect.Width, rect.Height);

        using var pen = new Pen(Color.Red, 2);
        e.Graphics.DrawRectangle(pen, localRect);

        var caption = DescribeElement(_highlighted);
        var captionSize = e.Graphics.MeasureString(caption, Font);
        var captionOrigin = new PointF(localRect.X, Math.Max(0, localRect.Y - captionSize.Height));

        using var backgroundBrush = new SolidBrush(Color.FromArgb(200, Color.Black));
        e.Graphics.FillRectangle(backgroundBrush, captionOrigin.X, captionOrigin.Y, captionSize.Width, captionSize.Height);
        using var textBrush = new SolidBrush(Color.White);
        e.Graphics.DrawString(caption, Font, textBrush, captionOrigin);
    }

    // A click passes through the overlay to the real control beneath it (by
    // design: confirming must never activate the target), which is not
    // discoverable on its own. This banner is the only on-screen indication
    // that F2/Esc, not a click, are how the user acts on the highlight.
    private void DrawBanner(Graphics g)
    {
        const string text = "F2 = Ziel bestätigen   |   Esc = Abbrechen";
        using var font = new Font(Font.FontFamily, 12f, FontStyle.Bold);
        var size = g.MeasureString(text, font);
        var x = (ClientSize.Width - size.Width) / 2f;
        const float y = 16f;

        using var backgroundBrush = new SolidBrush(Color.FromArgb(220, Color.Black));
        g.FillRectangle(backgroundBrush, x - 12, y - 6, size.Width + 24, size.Height + 12);
        using var textBrush = new SolidBrush(Color.White);
        g.DrawString(text, font, textBrush, x, y);
    }

    private void UpdateHighlight()
    {
        NativeMethods.GetCursorPos(out var cursor);

        AutomationElement? element;
        try
        {
            element = _automation.FromPoint(new Point(cursor.X, cursor.Y));
        }
        catch
        {
            element = null;
        }

        // Defensive: WS_EX_TRANSPARENT already excludes this window from hit
        // testing, but never highlight the overlay itself if it is somehow
        // still resolved.
        if (element is not null && element.Properties.NativeWindowHandle.ValueOrDefault == Handle)
        {
            element = null;
        }

        if (Equals(element, _highlighted)) return;

        _highlighted = element;
        Invalidate();
    }

    private void OnKeyDown(Keys key)
    {
        if (key == Keys.F2 && _highlighted is not null)
        {
            CapturedTarget = TargetSelectorCapture.Build(_highlighted, _automation);
            Close();
        }
        else if (key == Keys.Escape)
        {
            CapturedTarget = null;
            Close();
        }
    }

    private static string DescribeElement(AutomationElement element)
    {
        var processId = element.Properties.ProcessId.ValueOrDefault;
        string processName;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            processName = process.ProcessName;
        }
        catch
        {
            processName = $"pid {processId}";
        }

        return $"{processName} | {element.ControlType} | {element.Name}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Stop();
            _pollTimer.Dispose();
            _hook.KeyDown -= OnKeyDown;
            _hook.Dispose();
            _automation.Dispose();
        }

        base.Dispose(disposing);
    }
}
