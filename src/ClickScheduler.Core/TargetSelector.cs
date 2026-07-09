using System.Text.RegularExpressions;

namespace ClickScheduler.Core;

public enum WindowMatchMode { Exact, Contains, Regex }

public sealed record WindowSelector
{
    public string Name { get; }
    public WindowMatchMode MatchMode { get; }
    public string ClassName { get; }

    public WindowSelector(string name, WindowMatchMode matchMode, string className)
    {
        // Validated here so an invalid pattern is rejected at capture/edit
        // time rather than degrading to "not found" deep in the resolver.
        if (matchMode == WindowMatchMode.Regex)
        {
            try
            {
                _ = new Regex(name);
            }
            catch (ArgumentException ex)
            {
                throw new ArgumentException($"Invalid regex pattern for window match: '{name}'.", nameof(name), ex);
            }
        }

        Name = name;
        MatchMode = matchMode;
        ClassName = className;
    }
}

public sealed record ElementSelector(string? AutomationId, string? Name, string? ControlType, string? ClassName);

public sealed record AncestryStep(string ControlType, int ChildIndex);

public sealed record CachedFallback(Rectangle BoundingRectangle, Point ClickablePoint);

public sealed record TargetSelector(
    string ProcessExecutableName,
    WindowSelector Window,
    ElementSelector Element,
    IReadOnlyList<AncestryStep> Ancestry,
    CachedFallback? Cached = null);
