using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class CatchUpTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 9, 0, 0);

    [Fact]
    public void Prime_marks_a_past_once_trigger_as_expired_without_firing()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now.AddDays(-1)));

        var primed = CatchUp.Prime(action, Now);

        Assert.True(primed.Fired);
        Assert.False(primed.LastResult!.Success);
        Assert.Equal("Expired, not fired", primed.LastResult.Message);
        Assert.Null(TriggerEngine.NextDue(primed.Trigger, primed.LastFired, Now));
    }

    [Fact]
    public void Prime_leaves_a_not_yet_due_once_trigger_unchanged()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now.AddDays(1)));

        var primed = CatchUp.Prime(action, Now);

        Assert.Same(action, primed);
    }

    [Fact]
    public void Prime_leaves_an_already_fired_once_trigger_unchanged()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now.AddDays(-1)), lastFired: Now.AddDays(-1)) with
        {
            Fired = true,
        };

        var primed = CatchUp.Prime(action, Now);

        Assert.Same(action, primed);
    }

    [Fact]
    public void Prime_rolls_a_stale_daily_trigger_forward_to_its_next_future_occurrence()
    {
        var trigger = new DailyTrigger(new TimeOnly(9, 0), new HashSet<DayOfWeek>());
        var action = TestActionFactory.NewAction(trigger, lastFired: Now.AddDays(-10));

        var primed = CatchUp.Prime(action, Now);

        var nextDue = TriggerEngine.NextDue(primed.Trigger, primed.LastFired, Now);
        Assert.NotNull(nextDue);
        Assert.True(nextDue > Now);
    }

    [Fact]
    public void Prime_rolls_a_stale_interval_trigger_forward_to_its_next_future_occurrence()
    {
        var trigger = new IntervalTrigger(15);
        var action = TestActionFactory.NewAction(trigger, lastFired: Now.AddDays(-5));

        var primed = CatchUp.Prime(action, Now);

        var nextDue = TriggerEngine.NextDue(primed.Trigger, primed.LastFired, Now);
        Assert.NotNull(nextDue);
        Assert.True(nextDue > Now);
    }

    [Fact]
    public void PrimeAll_primes_every_action_in_the_list()
    {
        var actions = new[]
        {
            TestActionFactory.NewAction(new OnceTrigger(Now.AddDays(-1))),
            TestActionFactory.NewAction(new IntervalTrigger(15), lastFired: Now.AddDays(-5)),
        };

        var primed = CatchUp.PrimeAll(actions, Now);

        Assert.True(primed[0].Fired);
        Assert.True(TriggerEngine.NextDue(primed[1].Trigger, primed[1].LastFired, Now) > Now);
    }

    [Fact]
    public void Priming_a_stale_interval_trigger_prevents_the_following_tick_from_firing_it()
    {
        var trigger = new IntervalTrigger(1);
        var action = TestActionFactory.NewAction(trigger, lastFired: Now.AddDays(-3)); // ~4,320 missed occurrences

        var primed = CatchUp.Prime(action, Now);

        var resolver = FakeTargetResolver.AlwaysFound(new Point(0, 0));
        var clicker = FakeClicker.AlwaysSucceeds();
        var scheduler = new Scheduler(resolver, clicker);

        scheduler.Tick(new[] { primed }, Now);

        Assert.Equal(0, clicker.CallCount);
    }
}
