using ClickScheduler.Core;

namespace ClickScheduler.App;

internal sealed class RuntimeAutomationService : IDisposable
{
    private readonly FlaUiAutomationAdapter _automation = new();
    private readonly Scheduler _scheduler;

    public RuntimeAutomationService()
    {
        _scheduler = new Scheduler(_automation, _automation);
    }

    public IReadOnlyList<ScheduledAction> Tick(IReadOnlyList<ScheduledAction> actions, DateTime now) =>
        _scheduler.Tick(actions, now);

    public ResolveResult Resolve(TargetSelector target) => _automation.Resolve(target);

    public AutomationTestResult TestClick(TargetSelector target)
    {
        var resolved = _automation.Resolve(target);
        if (!resolved.Found) return new AutomationTestResult(false, false, resolved.Reason);

        var click = _automation.Click(resolved.Point);
        return new AutomationTestResult(true, click.Success, click.Reason);
    }

    public void Dispose() => _automation.Dispose();
}

internal sealed record AutomationTestResult(bool TargetFound, bool ClickSucceeded, string Reason);
