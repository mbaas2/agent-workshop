using ClickScheduler.Core;

namespace ClickScheduler.Core.Tests;

internal static class TestActionFactory
{
    public static ScheduledAction NewAction(
        Trigger trigger,
        string label = "notepad.exe",
        DateTime? lastFired = null,
        bool enabled = true,
        Guid? id = null) => new(
        Id: id ?? Guid.NewGuid(),
        Name: "Test action",
        Enabled: enabled,
        Trigger: trigger,
        Target: DefaultTarget(label),
        LastFired: lastFired);

    public static TargetSelector DefaultTarget(string label = "notepad.exe") => new(
        ProcessExecutableName: label,
        Window: new WindowSelector("Untitled - Notepad", WindowMatchMode.Exact, "Notepad"),
        Element: new ElementSelector(AutomationId: "Button", Name: null, ControlType: "Button", ClassName: null),
        Ancestry: Array.Empty<AncestryStep>());
}
