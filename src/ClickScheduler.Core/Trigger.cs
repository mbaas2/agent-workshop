namespace ClickScheduler.Core;

public abstract record Trigger;

public sealed record OnceTrigger(DateTime Instant) : Trigger;

public sealed record DailyTrigger(TimeOnly Time, IReadOnlySet<DayOfWeek> Weekdays) : Trigger;

public sealed record ActiveWindow(TimeOnly From, TimeOnly To);

public sealed record IntervalTrigger(int IntervalMinutes, ActiveWindow? Window = null) : Trigger;
