using System.Diagnostics;
using System.Text.RegularExpressions;
using ClickScheduler.Core;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
// WinForms' implicit global usings bring System.Drawing.Point into scope
// alongside Core's own Point; this alias resolves the ambiguity in favour of
// Core's, which is what ITargetResolver/IClicker are defined in terms of.
using Point = ClickScheduler.Core.Point;
using Application = FlaUI.Core.Application;

namespace ClickScheduler.App;

// ITargetResolver.Resolve and IClicker.Click are always called as a pair for
// the same target, within a single Scheduler.Fire call (see ClickScheduler.
// Core.Scheduler). Core's IClicker.Click(Point) has no window handle
// parameter, so this single adapter implements both interfaces and caches
// the resolved top-level window handle from Resolve for SetForegroundWindow
// in the Click call that immediately follows.
public sealed class FlaUiAutomationAdapter : ITargetResolver, IClicker, IDisposable
{
    private readonly UIA3Automation _automation = new();
    private IntPtr _lastResolvedWindowHandle;

    public ResolveResult Resolve(TargetSelector target)
    {
        try
        {
            var window = FindWindow(target);
            if (window is null)
            {
                return ResolveResult.NotFound($"No window matched process '{target.ProcessExecutableName}'.");
            }

            _lastResolvedWindowHandle = window.Properties.NativeWindowHandle.ValueOrDefault;

            var element = ResolveElement(window, target);
            if (element is not null)
            {
                var point = GetClickablePoint(element);
                if (point is not null) return ResolveResult.Success(point.Value);
            }

            if (target.Cached is { } cached)
            {
                var origin = window.BoundingRectangle.Location;
                return ResolveResult.Success(new Point(
                    origin.X + cached.ClickablePoint.X,
                    origin.Y + cached.ClickablePoint.Y));
            }

            return ResolveResult.NotFound(
                "No element matched AutomationId, properties, or ancestry, and no cached fallback is available.");
        }
        catch (Exception ex)
        {
            // A regex or automation timeout/failure degrades to "not found"
            // rather than throwing inside the tick loop.
            return ResolveResult.NotFound($"Resolve failed: {ex.Message}");
        }
    }

    public ClickResult Click(Point point)
    {
        var windowHandle = _lastResolvedWindowHandle;
        if (windowHandle == IntPtr.Zero)
        {
            return ClickResult.Failed("No resolved window to raise.");
        }

        if (!TryRaiseWindow(windowHandle))
        {
            return ClickResult.Failed("Could not bring the target window to the foreground.");
        }

        NativeMethods.GetCursorPos(out var originalCursor);
        try
        {
            NativeMethods.SetCursorPos(point.X, point.Y);
            NativeMethods.MouseEvent(NativeMethods.MouseEventFLeftDown, 0, 0, 0, IntPtr.Zero);
            NativeMethods.MouseEvent(NativeMethods.MouseEventFLeftUp, 0, 0, 0, IntPtr.Zero);
            return ClickResult.Ok();
        }
        finally
        {
            NativeMethods.SetCursorPos(originalCursor.X, originalCursor.Y);
        }
    }

    public void Dispose() => _automation.Dispose();

    private AutomationElement? FindWindow(TargetSelector target)
    {
        var windows = FindProcessWindows(target.ProcessExecutableName);
        if (windows.Length == 0)
        {
            windows = _automation.GetDesktop().FindAllChildren(cf => cf.ByControlType(ControlType.Window));
        }

        return windows.FirstOrDefault(window => MatchesWindow(window, target.Window));
    }

    private AutomationElement[] FindProcessWindows(string executableName)
    {
        var name = Path.GetFileNameWithoutExtension(executableName);
        var processes = Process.GetProcessesByName(name);
        try
        {
            return processes
                .SelectMany(process =>
                {
                    try
                    {
                        using var application = Application.Attach(process);
                        return (AutomationElement[])application.GetAllTopLevelWindows(_automation);
                    }
                    catch
                    {
                        return Array.Empty<AutomationElement>();
                    }
                })
                .ToArray();
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private static bool MatchesWindow(AutomationElement window, WindowSelector selector)
    {
        var name = window.Name ?? string.Empty;
        var matchesName = selector.MatchMode switch
        {
            WindowMatchMode.Exact => name == selector.Name,
            WindowMatchMode.Contains => name.Contains(selector.Name, StringComparison.Ordinal),
            WindowMatchMode.Regex => Regex.IsMatch(name, selector.Name),
            _ => false,
        };
        if (!matchesName) return false;

        return string.IsNullOrEmpty(selector.ClassName) || window.ClassName == selector.ClassName;
    }

    private static AutomationElement? ResolveElement(AutomationElement window, TargetSelector target)
    {
        if (!string.IsNullOrEmpty(target.Element.AutomationId))
        {
            var byAutomationId = window.FindFirstDescendant(cf => cf.ByAutomationId(target.Element.AutomationId));
            if (byAutomationId is not null) return byAutomationId;
        }

        var condition = BuildElementCondition(window.ConditionFactory, target.Element);
        if (condition is not null)
        {
            var byProperties = window.FindFirstDescendant(condition);
            if (byProperties is not null) return byProperties;
        }

        return ResolveByAncestry(window, target.Ancestry);
    }

    private static ConditionBase? BuildElementCondition(ConditionFactory cf, ElementSelector element)
    {
        ConditionBase? condition = null;

        if (!string.IsNullOrEmpty(element.Name))
        {
            condition = cf.ByName(element.Name);
        }

        if (!string.IsNullOrEmpty(element.ControlType) && Enum.TryParse<ControlType>(element.ControlType, out var controlType))
        {
            condition = condition is null ? cf.ByControlType(controlType) : condition.And(cf.ByControlType(controlType));
        }

        if (!string.IsNullOrEmpty(element.ClassName))
        {
            condition = condition is null ? cf.ByClassName(element.ClassName) : condition.And(cf.ByClassName(element.ClassName));
        }

        return condition;
    }

    private static AutomationElement? ResolveByAncestry(AutomationElement window, IReadOnlyList<AncestryStep> ancestry)
    {
        if (ancestry.Count == 0) return null;

        var current = window;
        foreach (var step in ancestry)
        {
            if (!Enum.TryParse<ControlType>(step.ControlType, out var controlType)) return null;

            var matches = current.FindAllChildren(cf => cf.ByControlType(controlType));
            if (step.ChildIndex < 0 || step.ChildIndex >= matches.Length) return null;

            current = matches[step.ChildIndex];
        }

        return current;
    }

    private static Point? GetClickablePoint(AutomationElement element)
    {
        if (element.TryGetClickablePoint(out var clickablePoint))
        {
            return new Point(clickablePoint.X, clickablePoint.Y);
        }

        var rect = element.BoundingRectangle;
        if (rect.IsEmpty) return null;

        return new Point(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));
    }

    private static bool TryRaiseWindow(IntPtr windowHandle)
    {
        NativeMethods.AllowSetForegroundWindow(NativeMethods.AnyProcessMayForeground);
        if (NativeMethods.SetForegroundWindow(windowHandle)) return true;

        var foregroundWindow = NativeMethods.GetForegroundWindow();
        var foregroundThreadId = NativeMethods.GetWindowThreadProcessId(foregroundWindow, out _);
        var currentThreadId = NativeMethods.GetCurrentThreadId();

        if (foregroundThreadId == currentThreadId)
        {
            return NativeMethods.SetForegroundWindow(windowHandle);
        }

        NativeMethods.AttachThreadInput(currentThreadId, foregroundThreadId, true);
        try
        {
            return NativeMethods.SetForegroundWindow(windowHandle);
        }
        finally
        {
            NativeMethods.AttachThreadInput(currentThreadId, foregroundThreadId, false);
        }
    }
}
