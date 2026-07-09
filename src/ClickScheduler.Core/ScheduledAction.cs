namespace ClickScheduler.Core;

public sealed record FireResult(DateTime Timestamp, bool Success, string Message);

public sealed record ScheduledAction(
    Guid Id,
    string Name,
    bool Enabled,
    Trigger Trigger,
    TargetSelector Target,
    DateTime? LastFired = null,
    bool Fired = false,
    FireResult? LastResult = null);
