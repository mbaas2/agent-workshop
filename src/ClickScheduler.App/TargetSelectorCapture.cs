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

        return new TargetSelector(
            ProcessExecutableName: ResolveExecutableName(window),
            Window: new WindowSelector(window.Name ?? string.Empty, WindowMatchMode.Exact, window.ClassName ?? string.Empty),
            Element: new ElementSelector(
                AutomationId: NullIfEmpty(element.AutomationId),
                Name: NullIfEmpty(element.Name),
                ControlType: element.ControlType.ToString(),
                ClassName: NullIfEmpty(element.ClassName)),
            Ancestry: ancestry,
            Cached: BuildCachedFallback(element, window));
    }

    private static (AutomationElement Window, IReadOnlyList<AncestryStep> Ancestry) WalkToWindow(
        AutomationElement element, AutomationBase automation)
    {
        var desktop = automation.GetDesktop();
        var steps = new List<AncestryStep>();
        var current = element;

        while (current.Parent is { } parent && !automation.Compare(parent, desktop))
        {
            var siblings = parent.FindAllChildren(cf => cf.ByControlType(current.ControlType));
            var index = Array.IndexOf(siblings, current);
            steps.Insert(0, new AncestryStep(current.ControlType.ToString(), index));
            current = parent;
        }

        return (current, steps);
    }

    private static CachedFallback? BuildCachedFallback(AutomationElement element, AutomationElement window)
    {
        var point = ClickablePointResolution.GetClickablePoint(element);
        if (point is null) return null;

        var elementRect = element.BoundingRectangle;
        var windowOrigin = window.BoundingRectangle.Location;

        return new CachedFallback(
            new Rectangle(elementRect.X - windowOrigin.X, elementRect.Y - windowOrigin.Y, elementRect.Width, elementRect.Height),
            new Point(point.Value.X - windowOrigin.X, point.Value.Y - windowOrigin.Y));
    }

    private static string ResolveExecutableName(AutomationElement window)
    {
        var processId = window.Properties.ProcessId.ValueOrDefault;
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

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
