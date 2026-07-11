using System.Diagnostics;
using System.Drawing;
using FlaUI.Core.AutomationElements;
using FlaUI.UIA3;
using TargetSelector = ClickScheduler.Core.TargetSelector;

namespace ClickScheduler.App;

internal sealed class CaptureAutomationService : IDisposable
{
    private readonly UIA3Automation _automation = new();
    private AutomationElement? _current;

    public CaptureHighlight? FindAt(System.Drawing.Point cursor, IntPtr overlayHandle)
    {
        AutomationElement? element;
        try
        {
            element = _automation.FromPoint(cursor);
        }
        catch (Exception)
        {
            element = null;
        }

        if (element is not null && NativeHandle(element) == overlayHandle)
        {
            element = null;
        }

        _current = element;
        if (element is null) return null;

        var rectangle = UiAutomationProperty.ReadOrDefault(
            () => element.BoundingRectangle,
            Rectangle.Empty);
        if (rectangle.IsEmpty) return null;

        return new CaptureHighlight(rectangle, DescribeElement(element));
    }

    public CaptureBuildResult BuildTarget()
    {
        if (_current is null)
        {
            return CaptureBuildResult.Failed("Kein Ziel unter dem Mauszeiger.");
        }

        try
        {
            return CaptureBuildResult.Succeeded(TargetSelectorCapture.Build(_current, _automation));
        }
        catch (Exception ex)
        {
            return CaptureBuildResult.Failed($"Ziel konnte nicht erfasst werden: {ex.Message}");
        }
    }

    public void Dispose() => _automation.Dispose();

    private static IntPtr NativeHandle(AutomationElement element) =>
        UiAutomationProperty.ReadOrDefault(
            () => new IntPtr(element.Properties.NativeWindowHandle.ValueOrDefault),
            IntPtr.Zero);

    private static string DescribeElement(AutomationElement element)
    {
        var processId = UiAutomationProperty.ReadOrDefault(
            () => element.Properties.ProcessId.ValueOrDefault,
            0);
        var processName = $"pid {processId}";
        if (processId != 0)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                processName = process.ProcessName;
            }
            catch (Exception)
            {
            }
        }

        var controlType = UiAutomationProperty.ReadOrDefault(
            () => element.ControlType.ToString(),
            "Unknown");
        var name = UiAutomationProperty.ReadOrDefault(() => element.Name, string.Empty);
        return $"{processName} | {controlType} | {name}";
    }
}

internal sealed record CaptureHighlight(Rectangle Rectangle, string Caption);

internal sealed record CaptureBuildResult(TargetSelector? Target, string Error)
{
    public static CaptureBuildResult Succeeded(TargetSelector target) => new(target, string.Empty);
    public static CaptureBuildResult Failed(string error) => new(null, error);
}
