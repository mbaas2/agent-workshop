using ClickScheduler.Core;

namespace ClickScheduler.App;

internal static class TriggerFormatting
{
    private static readonly string[] WeekdayAbbreviations = { "So", "Mo", "Di", "Mi", "Do", "Fr", "Sa" };

    public static string DescribeTrigger(Trigger trigger) => trigger switch
    {
        OnceTrigger once => $"Einmalig: {once.Instant:dd.MM.yyyy HH:mm}",
        DailyTrigger daily => $"Täglich {daily.Time:HH\\:mm}, {DescribeWeekdays(daily.Weekdays)}",
        IntervalTrigger interval => DescribeInterval(interval),
        _ => trigger.GetType().Name,
    };

    private static string DescribeWeekdays(IReadOnlySet<DayOfWeek> weekdays)
    {
        if (weekdays.Count == 0) return "jeden Tag";

        var ordered = weekdays.OrderBy(day => ((int)day + 6) % 7); // Monday first
        return string.Join(", ", ordered.Select(day => WeekdayAbbreviations[(int)day]));
    }

    private static string DescribeInterval(IntervalTrigger interval)
    {
        var summary = $"Alle {interval.IntervalMinutes} Min.";
        return interval.Window is { } window
            ? $"{summary} ({window.From:HH\\:mm}-{window.To:HH\\:mm} Uhr)"
            : summary;
    }

    public static string DescribeLastResult(FireResult? lastResult)
    {
        if (lastResult is null) return string.Empty;

        var outcome = lastResult.Success ? "Erfolgreich" : "Fehlgeschlagen";
        var suffix = string.IsNullOrEmpty(lastResult.Message) ? string.Empty : $" ({lastResult.Message})";
        return $"{outcome} um {lastResult.Timestamp:dd.MM.yyyy HH:mm:ss}{suffix}";
    }

    public static string DescribeNextDue(ScheduledAction action, DateTime now)
    {
        if (!action.Enabled) return "Inaktiv";

        var nextDue = TriggerEngine.NextDue(action.Trigger, action.LastFired, now);
        return nextDue is null ? "-" : nextDue.Value.ToString("dd.MM.yyyy HH:mm:ss");
    }
}
