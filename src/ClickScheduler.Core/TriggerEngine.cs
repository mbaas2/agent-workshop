namespace ClickScheduler.Core;

public static class TriggerEngine
{
    private static readonly IReadOnlySet<DayOfWeek> AllDays = new HashSet<DayOfWeek>(Enum.GetValues<DayOfWeek>());

    public static DateTime? NextDue(Trigger trigger, DateTime? lastFired, DateTime now, TimeZoneInfo? timeZone = null)
    {
        return trigger switch
        {
            OnceTrigger once => NextDueOnce(once, lastFired),
            DailyTrigger daily => NextDueDaily(daily, lastFired, now, timeZone ?? TimeZoneInfo.Local),
            IntervalTrigger interval => NextDueInterval(interval, lastFired, now),
            _ => throw new NotSupportedException($"Unknown trigger type: {trigger.GetType()}"),
        };
    }

    public static bool IsDue(Trigger trigger, DateTime? lastFired, DateTime now, TimeZoneInfo? timeZone = null)
    {
        var nextDue = NextDue(trigger, lastFired, now, timeZone);
        return nextDue is not null && nextDue <= now;
    }

    // A Once trigger has exactly one occurrence. Anything other than "never
    // fired, or fired before the instant" means that occurrence is consumed.
    private static DateTime? NextDueOnce(OnceTrigger once, DateTime? lastFired) =>
        lastFired is null || lastFired < once.Instant ? once.Instant : null;

    private static DateTime NextDueDaily(DailyTrigger daily, DateTime? lastFired, DateTime now, TimeZoneInfo timeZone)
    {
        var reference = lastFired ?? now;
        var weekdays = daily.Weekdays.Count == 0 ? AllDays : daily.Weekdays;

        // Inclusive when never fired: a fresh action whose target time equals
        // "now" exactly is due now, not tomorrow. Strict once fired: otherwise
        // the just-consumed occurrence, with lastFired equal to it, would be
        // returned again on the next call.
        var requireStrict = lastFired is not null;

        for (var offset = 0; offset <= 7; offset++)
        {
            var date = reference.Date.AddDays(offset);
            if (!weekdays.Contains(date.DayOfWeek)) continue;

            var candidate = ResolveSpringForwardGap(date + daily.Time.ToTimeSpan(), timeZone);
            var isCandidateDue = requireStrict ? candidate > reference : candidate >= reference;
            if (isCandidateDue) return candidate;
        }

        throw new InvalidOperationException("No matching weekday found within the search window.");
    }

    // Steps past a spring-forward gap one minute at a time rather than
    // hard-coding a one-hour shift, so it is correct for any gap size the zone
    // defines. Fall-back needs no equivalent handling: candidates are compared
    // as plain DateTime values, so a lastFired equal to today's ambiguous-hour
    // occurrence already excludes it via the same strict-after rule that
    // handles ordinary weekday roll-over.
    private static DateTime ResolveSpringForwardGap(DateTime local, TimeZoneInfo timeZone)
    {
        while (timeZone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }
        return local;
    }

    private static DateTime NextDueInterval(IntervalTrigger interval, DateTime? lastFired, DateTime now)
    {
        var reference = lastFired ?? now;
        var naive = reference.AddMinutes(interval.IntervalMinutes);
        return interval.Window is null ? naive : AdjustForActiveWindow(naive, interval.Window);
    }

    private static DateTime AdjustForActiveWindow(DateTime naive, ActiveWindow window)
    {
        var time = TimeOnly.FromDateTime(naive);
        var inWindow = window.From <= window.To
            ? time >= window.From && time < window.To
            : time >= window.From || time < window.To; // crosses midnight

        if (inWindow) return naive;

        var todayOpen = naive.Date + window.From.ToTimeSpan();
        return todayOpen > naive ? todayOpen : todayOpen.AddDays(1);
    }
}
