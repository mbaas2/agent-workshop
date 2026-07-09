using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class SchedulerTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 9, 0, 0);

    [Fact]
    public void Tick_resolves_then_clicks_a_due_action_exactly_once_and_records_success()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now));
        var resolver = FakeTargetResolver.AlwaysFound(new Point(10, 20));
        var clicker = FakeClicker.AlwaysSucceeds();
        var scheduler = new Scheduler(resolver, clicker);

        var result = Assert.Single(scheduler.Tick(new[] { action }, Now));

        Assert.Equal(1, resolver.CallCount);
        Assert.Equal(1, clicker.CallCount);
        Assert.True(result.LastResult!.Success);
        Assert.Equal(Now, result.LastFired);
        Assert.True(result.Fired);
    }

    [Fact]
    public void Tick_records_failure_and_skips_the_click_when_resolve_finds_nothing()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now));
        var resolver = FakeTargetResolver.AlwaysNotFound("window not found");
        var clicker = FakeClicker.AlwaysSucceeds();
        var scheduler = new Scheduler(resolver, clicker);

        var result = Assert.Single(scheduler.Tick(new[] { action }, Now));

        Assert.Equal(0, clicker.CallCount);
        Assert.False(result.LastResult!.Success);
        Assert.Equal("window not found", result.LastResult.Message);
        Assert.Equal(Now, result.LastFired);
    }

    [Fact]
    public void Tick_advances_past_a_failed_click_and_does_not_retry_the_same_occurrence()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now));
        var resolver = FakeTargetResolver.AlwaysFound(new Point(10, 20));
        var clicker = FakeClicker.AlwaysFails("click rejected");
        var scheduler = new Scheduler(resolver, clicker);

        var afterFirstTick = scheduler.Tick(new[] { action }, Now);
        var afterSecondTick = scheduler.Tick(afterFirstTick, Now);

        Assert.False(Assert.Single(afterFirstTick).LastResult!.Success);
        Assert.Equal(1, clicker.CallCount);
        Assert.Same(afterFirstTick, afterSecondTick);
    }

    [Fact]
    public void Tick_skips_a_second_tick_that_arrives_while_a_click_is_in_progress()
    {
        var action = TestActionFactory.NewAction(new OnceTrigger(Now));
        var resolver = FakeTargetResolver.AlwaysFound(new Point(1, 1));
        Scheduler? scheduler = null;
        IReadOnlyList<ScheduledAction>? nestedTickResult = null;

        var clicker = new FakeClicker(point =>
        {
            // Simulates a second tick arriving while this click is still running.
            nestedTickResult = scheduler!.Tick(new[] { action }, Now);
            return ClickResult.Ok();
        });
        scheduler = new Scheduler(resolver, clicker);

        var outerResult = scheduler.Tick(new[] { action }, Now);

        Assert.NotNull(nestedTickResult);
        Assert.Same(action, Assert.Single(nestedTickResult!));
        Assert.True(Assert.Single(outerResult).LastResult!.Success);
        Assert.Equal(1, clicker.CallCount);
    }

    [Fact]
    public void Tick_fires_a_far_past_stale_action_exactly_once_not_once_per_missed_occurrence()
    {
        var trigger = new IntervalTrigger(1);
        var action = TestActionFactory.NewAction(trigger, lastFired: Now.AddDays(-3)); // ~4,320 missed occurrences
        var resolver = FakeTargetResolver.AlwaysFound(new Point(0, 0));
        var clicker = FakeClicker.AlwaysSucceeds();
        var scheduler = new Scheduler(resolver, clicker);

        scheduler.Tick(new[] { action }, Now);

        Assert.Equal(1, clicker.CallCount);
    }

    [Fact]
    public void Tick_fires_multiple_due_actions_in_order_by_nextDue_then_id()
    {
        var early = TestActionFactory.NewAction(
            new OnceTrigger(Now.AddMinutes(-5)),
            label: "early.exe",
            id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var lateHigherId = TestActionFactory.NewAction(
            new OnceTrigger(Now),
            label: "late-higher-id.exe",
            id: Guid.Parse("00000000-0000-0000-0000-000000000003"));
        var lateLowerId = TestActionFactory.NewAction(
            new OnceTrigger(Now),
            label: "late-lower-id.exe",
            id: Guid.Parse("00000000-0000-0000-0000-000000000002"));

        var resolver = FakeTargetResolver.AlwaysFound(new Point(0, 0));
        var clicker = FakeClicker.AlwaysSucceeds();
        var scheduler = new Scheduler(resolver, clicker);

        scheduler.Tick(new[] { lateHigherId, early, lateLowerId }, Now);

        Assert.Equal(
            new[] { "early.exe", "late-lower-id.exe", "late-higher-id.exe" },
            resolver.ResolvedLabels);
    }
}
