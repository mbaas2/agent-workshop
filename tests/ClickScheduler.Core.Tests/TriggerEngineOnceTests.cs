using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class TriggerEngineOnceTests
{
    [Fact]
    public void NextDue_returns_the_instant_when_never_fired()
    {
        var instant = new DateTime(2026, 1, 1, 9, 0, 0);
        var trigger = new OnceTrigger(instant);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: null, now: new DateTime(2025, 12, 1));

        Assert.Equal(instant, nextDue);
    }

    [Fact]
    public void NextDue_returns_null_once_fired_at_the_instant()
    {
        var instant = new DateTime(2026, 1, 1, 9, 0, 0);
        var trigger = new OnceTrigger(instant);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: instant, now: new DateTime(2026, 6, 1));

        Assert.Null(nextDue);
    }

    [Fact]
    public void NextDue_returns_null_once_fired_after_the_instant()
    {
        var instant = new DateTime(2026, 1, 1, 9, 0, 0);
        var trigger = new OnceTrigger(instant);

        var nextDue = TriggerEngine.NextDue(trigger, lastFired: instant.AddMinutes(1), now: new DateTime(2026, 6, 1));

        Assert.Null(nextDue);
    }

    [Fact]
    public void IsDue_is_false_before_the_instant_arrives()
    {
        var instant = new DateTime(2026, 1, 1, 9, 0, 0);
        var trigger = new OnceTrigger(instant);

        var isDue = TriggerEngine.IsDue(trigger, lastFired: null, now: instant.AddMinutes(-1));

        Assert.False(isDue);
    }

    [Fact]
    public void IsDue_is_true_once_the_instant_arrives_and_it_has_not_fired()
    {
        var instant = new DateTime(2026, 1, 1, 9, 0, 0);
        var trigger = new OnceTrigger(instant);

        var isDue = TriggerEngine.IsDue(trigger, lastFired: null, now: instant);

        Assert.True(isDue);
    }

    [Fact]
    public void IsDue_is_false_once_it_has_fired_regardless_of_now()
    {
        var instant = new DateTime(2026, 1, 1, 9, 0, 0);
        var trigger = new OnceTrigger(instant);

        var isDue = TriggerEngine.IsDue(trigger, lastFired: instant, now: instant.AddYears(1));

        Assert.False(isDue);
    }
}
