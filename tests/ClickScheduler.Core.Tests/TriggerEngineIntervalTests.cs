using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class TriggerEngineIntervalTests
{
    [Fact]
    public void NextDue_first_fire_is_now_plus_the_interval_not_immediate()
    {
        var trigger = new IntervalTrigger(IntervalMinutes: 15);
        var now = new DateTime(2026, 1, 1, 10, 0, 0);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now);

        Assert.Equal(new DateTime(2026, 1, 1, 10, 15, 0), nextDue);
    }

    [Fact]
    public void NextDue_advances_from_lastFired_by_one_interval()
    {
        var trigger = new IntervalTrigger(IntervalMinutes: 15);
        var lastFired = new DateTime(2026, 1, 1, 10, 0, 0);
        var now = lastFired.AddMinutes(5); // now is irrelevant once lastFired is set

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now);

        Assert.Equal(new DateTime(2026, 1, 1, 10, 15, 0), nextDue);
    }

    [Fact]
    public void NextDue_leaves_the_candidate_unchanged_when_inside_the_active_window()
    {
        var window = new ActiveWindow(new TimeOnly(9, 0), new TimeOnly(17, 0));
        var trigger = new IntervalTrigger(IntervalMinutes: 15, window);
        var lastFired = new DateTime(2026, 1, 1, 9, 30, 0);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now: lastFired);

        Assert.Equal(new DateTime(2026, 1, 1, 9, 45, 0), nextDue);
    }

    [Fact]
    public void NextDue_snaps_forward_to_the_same_days_window_open_when_the_candidate_precedes_it()
    {
        var window = new ActiveWindow(new TimeOnly(9, 0), new TimeOnly(17, 0));
        var trigger = new IntervalTrigger(IntervalMinutes: 30, window);
        var lastFired = new DateTime(2026, 1, 1, 5, 0, 0);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now: lastFired);

        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_snaps_forward_to_the_next_days_window_open_when_the_candidate_is_past_it()
    {
        var window = new ActiveWindow(new TimeOnly(9, 0), new TimeOnly(17, 0));
        var trigger = new IntervalTrigger(IntervalMinutes: 30, window);
        var lastFired = new DateTime(2026, 1, 1, 16, 50, 0);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now: lastFired);

        Assert.Equal(new DateTime(2026, 1, 2, 9, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_treats_a_midnight_crossing_window_as_including_early_morning_time()
    {
        var window = new ActiveWindow(new TimeOnly(22, 0), new TimeOnly(2, 0));
        var trigger = new IntervalTrigger(IntervalMinutes: 30, window);
        var lastFired = new DateTime(2026, 1, 1, 0, 30, 0); // 01:00, inside 22:00-02:00

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now: lastFired);

        Assert.Equal(new DateTime(2026, 1, 1, 1, 0, 0), nextDue);
    }

    [Fact]
    public void NextDue_treats_a_midnight_crossing_window_as_excluding_daytime()
    {
        var window = new ActiveWindow(new TimeOnly(22, 0), new TimeOnly(2, 0));
        var trigger = new IntervalTrigger(IntervalMinutes: 30, window);
        var lastFired = new DateTime(2026, 1, 1, 9, 30, 0); // candidate 10:00, outside the window

        var nextDue = TriggerEngine.NextDue(trigger, lastFired, now: lastFired);

        Assert.Equal(new DateTime(2026, 1, 1, 22, 0, 0), nextDue);
    }

    [Fact]
    public void IsDue_is_false_when_the_next_occurrence_is_still_upcoming()
    {
        var trigger = new IntervalTrigger(IntervalMinutes: 15);
        var now = new DateTime(2026, 1, 1, 10, 0, 0);

        var isDue = TriggerEngine.IsDue(trigger, lastFired: null, now);

        Assert.False(isDue);
    }

    [Fact]
    public void IsDue_is_true_when_the_next_occurrence_has_arrived()
    {
        var trigger = new IntervalTrigger(IntervalMinutes: 15);
        var lastFired = new DateTime(2026, 1, 1, 10, 0, 0);
        var now = lastFired.AddMinutes(15);

        var isDue = TriggerEngine.IsDue(trigger, lastFired, now);

        Assert.True(isDue);
    }
}
