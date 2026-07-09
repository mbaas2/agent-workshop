using System.Text.Json.Serialization;

namespace ClickScheduler.Core;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(OnceTrigger), "once")]
[JsonDerivedType(typeof(DailyTrigger), "daily")]
[JsonDerivedType(typeof(IntervalTrigger), "interval")]
public abstract record Trigger;

public sealed record OnceTrigger(DateTime Instant) : Trigger;

public sealed record DailyTrigger(TimeOnly Time, IReadOnlySet<DayOfWeek> Weekdays) : Trigger
{
    // HashSet<T> has no value-based Equals, so the record-synthesised
    // comparison would treat two DailyTriggers with identical weekdays as
    // unequal whenever Weekdays is a separately-constructed instance (as it
    // always is after a JSON round-trip).
    public bool Equals(DailyTrigger? other) =>
        other is not null && Time == other.Time && Weekdays.SetEquals(other.Weekdays);

    public override int GetHashCode() =>
        HashCode.Combine(Time, Weekdays.Aggregate(0, (hash, day) => hash ^ day.GetHashCode()));
}

public sealed record ActiveWindow(TimeOnly From, TimeOnly To);

public sealed record IntervalTrigger(int IntervalMinutes, ActiveWindow? Window = null) : Trigger;
