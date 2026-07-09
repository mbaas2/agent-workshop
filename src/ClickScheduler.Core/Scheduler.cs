using System.Threading;

namespace ClickScheduler.Core;

public sealed class Scheduler
{
    private readonly ITargetResolver _resolver;
    private readonly IClicker _clicker;
    private int _clicking;

    public Scheduler(ITargetResolver resolver, IClicker clicker)
    {
        _resolver = resolver;
        _clicker = clicker;
    }

    public IReadOnlyList<ScheduledAction> Tick(IReadOnlyList<ScheduledAction> actions, DateTime now)
    {
        // A physical click can outlast the tick interval; a tick arriving
        // while the previous one is still clicking is skipped rather than
        // queued, so ticks never pile up.
        if (Interlocked.CompareExchange(ref _clicking, 1, 0) != 0)
        {
            return actions;
        }

        try
        {
            var due = actions
                .Select((action, index) => (action, index, nextDue: TriggerEngine.NextDue(action.Trigger, action.LastFired, now)))
                .Where(x => x.action.Enabled && x.nextDue is not null && x.nextDue <= now)
                .OrderBy(x => x.nextDue)
                .ThenBy(x => x.action.Id)
                .ToList();

            if (due.Count == 0) return actions;

            var result = actions.ToList();
            foreach (var (action, index, _) in due)
            {
                result[index] = Fire(action, now);
            }

            return result;
        }
        finally
        {
            Interlocked.Exchange(ref _clicking, 0);
        }
    }

    private ScheduledAction Fire(ScheduledAction action, DateTime now)
    {
        var resolved = _resolver.Resolve(action.Target);

        // Advances the schedule on every attempt, success or failure: a
        // failed resolve or click does not retry the same occurrence.
        var result = resolved.Found
            ? ToFireResult(now, _clicker.Click(resolved.Point))
            : new FireResult(now, Success: false, resolved.Reason);

        return action with
        {
            LastFired = now,
            Fired = action.Fired || action.Trigger is OnceTrigger,
            LastResult = result,
        };
    }

    private static FireResult ToFireResult(DateTime now, ClickResult click) =>
        new(now, click.Success, click.Success ? string.Empty : click.Reason);
}
