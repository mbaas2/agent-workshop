using ClickScheduler.Core;
using FlaUI.Core.AutomationElements;
using Point = ClickScheduler.Core.Point;

namespace ClickScheduler.App;

internal static class ClickablePointResolution
{
    public static Point? GetClickablePoint(AutomationElement element)
    {
        if (element.TryGetClickablePoint(out var clickablePoint))
        {
            return new Point(clickablePoint.X, clickablePoint.Y);
        }

        var rect = element.BoundingRectangle;
        if (rect.IsEmpty) return null;

        return new Point(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
    }
}
