using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class TriggerEngineDailyTests
{
    private static readonly TimeZoneInfo Utc = TimeZoneInfo.Utc;
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");

    private static readonly IReadOnlySet<DayOfWeek> EveryDay = new HashSet<DayOfWeek>();

    [Fact]
    public void NextDue_returns_todays_occurrence_when_the_time_has_not_yet_passed()
    {
        var trigger = new DailyTrigger(new TimeOnly(9, 0), EveryDay);
        var now = new DateTime(2026, 1, 1, 8, 0, 0); // Thursday

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now, Utc);

        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_returns_todays_occurrence_when_now_exactly_equals_the_target_time()
    {
        var trigger = new DailyTrigger(new TimeOnly(9, 0), EveryDay);
        var now = new DateTime(2026, 1, 1, 9, 0, 0);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now, Utc);

        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_rolls_over_to_tomorrow_when_todays_time_has_already_passed()
    {
        var trigger = new DailyTrigger(new TimeOnly(9, 0), EveryDay);
        var now = new DateTime(2026, 1, 1, 10, 0, 0); // Thursday, 09:00 already gone

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now, Utc);

        Assert.Equal(new DateTime(2026, 1, 2, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_rolls_over_to_the_next_selected_weekday()
    {
        var weekdays = new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Wednesday };
        var trigger = new DailyTrigger(new TimeOnly(9, 0), weekdays);
        var now = new DateTime(2026, 1, 1, 12, 0, 0); // Thursday; next selected day is Monday 5th

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now, Utc);

        Assert.Equal(new DateTime(2026, 1, 5, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_skips_the_just_fired_occurrence_and_rolls_a_full_week_forward()
    {
        var weekdays = new HashSet<DayOfWeek> { DayOfWeek.Monday };
        var trigger = new DailyTrigger(new TimeOnly(9, 0), weekdays);
        var lastFired = new DateTime(2026, 1, 5, 9, 0, 0); // Monday, just fired
        var now = lastFired.AddMinutes(5);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now, Utc);

        Assert.Equal(new DateTime(2026, 1, 12, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_shifts_forward_past_a_nonexistent_spring_forward_time()
    {
        // Europe/Berlin, 2026-03-29: clocks jump from 02:00 to 03:00; 02:30 does not exist.
        var trigger = new DailyTrigger(new TimeOnly(2, 30), EveryDay);
        var now = new DateTime(2026, 3, 29, 0, 0, 0);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now, Berlin);

        Assert.Equal(new DateTime(2026, 3, 29, 3, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_fires_once_across_the_fall_back_repeated_hour()
    {
        // Europe/Berlin, 2026-10-25: clocks fall back from 03:00 to 02:00; 02:30 occurs twice.
        var trigger = new DailyTrigger(new TimeOnly(2, 30), EveryDay);
        var firstFire = TriggerEngine.NextDue(
            trigger, lastFired: null, now: new DateTime(2026, 10, 25, 0, 0, 0), Berlin);

        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), firstFire);

        var secondNextDue = TriggerEngine.NextDue(
            trigger, lastFired: firstFire, now: firstFire!.Value.AddMinutes(5), Berlin);

        Assert.Equal(new DateTime(2026, 10, 26, 2, 30, 0), secondNextDue);
    }

    [Fact]
    public void IsDue_is_false_when_the_next_occurrence_is_still_upcoming()
    {
        var trigger = new DailyTrigger(new TimeOnly(9, 0), EveryDay);
        var now = new DateTime(2026, 1, 1, 8, 0, 0);

        var isDue = TriggerEngine.IsDue(trigger, lastFired: null, now, Utc);

        Assert.False(isDue);
    }

    [Fact]
    public void IsDue_is_true_when_the_next_occurrence_has_arrived()
    {
        var trigger = new DailyTrigger(new TimeOnly(9, 0), EveryDay);
        var now = new DateTime(2026, 1, 1, 9, 0, 0);

        var isDue = TriggerEngine.IsDue(trigger, lastFired: null, now, Utc);

        Assert.True(isDue);
    }
}
