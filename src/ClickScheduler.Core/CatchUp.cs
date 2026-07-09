namespace ClickScheduler.Core;

// Occurrences missed while the app was closed are skipped, not replayed. On
// launch, and whenever a tick gap far exceeds the tick interval (sleep/resume
// or a wall-clock jump), each action is primed against the current time
// rather than left to fire once per missed occurrence.
public static class CatchUp
{
    private const string ExpiredMessage = "Expired, not fired";

    public static IReadOnlyList<ScheduledAction> PrimeAll(IReadOnlyList<ScheduledAction> actions, DateTime now) =>
        actions.Select(action => Prime(action, now)).ToList();

    public static ScheduledAction Prime(ScheduledAction action, DateTime now)
    {
        if (action.Trigger is OnceTrigger once)
        {
            var next = TriggerEngine.NextDue(once, action.LastFired, now);
            if (next is null || next > now) return action;

            return action with
            {
                Fired = true,
                LastFired = next,
                LastResult = new FireResult(now, Success: false, ExpiredMessage),
            };
        }

        var lastFired = action.LastFired;
        DateTime? next2;
        while ((next2 = TriggerEngine.NextDue(action.Trigger, lastFired, now)) is not null && next2 <= now)
        {
            lastFired = next2;
        }

        return lastFired == action.LastFired ? action : action with { LastFired = lastFired };
    }
}
