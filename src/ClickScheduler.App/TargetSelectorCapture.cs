using System.Diagnostics;
using ClickScheduler.Core;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using Point = ClickScheduler.Core.Point;
using Rectangle = ClickScheduler.Core.Rectangle;

namespace ClickScheduler.App;

// Builds a TargetSelector from a live element captured under the cursor: the
// element's own properties for the AutomationId/property resolution tiers,
// its ancestry up to the top-level window for the ancestry fallback, and its
// current bounding rectangle/clickable point (relative to the window) as an
// initial cached fallback.
internal static class TargetSelectorCapture
{
    public static TargetSelector Build(AutomationElement element, AutomationBase automation)
    {
        var (window, ancestry) = WalkToWindow(element, automation);
        var windowName = UiAutomationProperty.ReadOrDefault(() => window.Name, string.Empty);
        var windowClassName = UiAutomationProperty.ReadOrDefault(() => window.ClassName, string.Empty);
        var automationId = UiAutomationProperty.ReadOrDefault(() => element.AutomationId, string.Empty);
        var elementName = UiAutomationProperty.ReadOrDefault(() => element.Name, string.Empty);
        var controlType = UiAutomationProperty.ReadOrDefault(() => element.ControlType.ToString(), string.Empty);
        var elementClassName = UiAutomationProperty.ReadOrDefault(() => element.ClassName, string.Empty);

        return new TargetSelector(
            ProcessExecutableName: ResolveExecutableName(window),
            Window: new WindowSelector(windowName, WindowMatchMode.Exact, windowClassName),
            Element: new ElementSelector(
                AutomationId: NullIfEmpty(automationId),
                Name: NullIfEmpty(elementName),
                ControlType: NullIfEmpty(controlType),
                ClassName: NullIfEmpty(elementClassName)),
            Ancestry: ancestry,
            Cached: BuildCachedFallback(element, window));
    }

    private static (AutomationElement Window, IReadOnlyList<AncestryStep> Ancestry) WalkToWindow(
        AutomationElement element, AutomationBase automation)
    {
        var desktop = automation.GetDesktop();
        var steps = new List<AncestryStep>();
        var current = element;

        while (TryGetParent(current) is { } parent && !automation.Compare(parent, desktop))
        {
            try
            {
                var controlType = current.ControlType;
                var siblings = parent.FindAllChildren(cf => cf.ByControlType(controlType));
                var index = Array.IndexOf(siblings, current);
                steps.Insert(0, new AncestryStep(controlType.ToString(), index));
            }
            catch (Exception)
            {
                break;
            }

            current = parent;
        }

        return (current, steps);
    }

    private static CachedFallback? BuildCachedFallback(AutomationElement element, AutomationElement window)
    {
        var point = ClickablePointResolution.GetClickablePoint(element);
        if (point is null) return null;

        var elementRect = UiAutomationProperty.ReadOrDefault(
            () => element.BoundingRectangle,
            System.Drawing.Rectangle.Empty);
        var windowRect = UiAutomationProperty.ReadOrDefault(
            () => window.BoundingRectangle,
            System.Drawing.Rectangle.Empty);
        if (elementRect.IsEmpty || windowRect.IsEmpty) return null;

        var windowOrigin = windowRect.Location;

        return new CachedFallback(
            new Rectangle(elementRect.X - windowOrigin.X, elementRect.Y - windowOrigin.Y, elementRect.Width, elementRect.Height),
            new Point(point.Value.X - windowOrigin.X, point.Value.Y - windowOrigin.Y));
    }

    private static string ResolveExecutableName(AutomationElement window)
    {
        var processId = UiAutomationProperty.ReadOrDefault(
            () => window.Properties.ProcessId.ValueOrDefault,
            0);
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName + ".exe";
        }
        catch
        {
            return string.Empty;
        }
    }

    private static AutomationElement? TryGetParent(AutomationElement element) =>
        UiAutomationProperty.ReadOrDefault<AutomationElement?>(() => element.Parent, null);

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
