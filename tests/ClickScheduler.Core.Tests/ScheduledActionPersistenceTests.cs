using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class ScheduledActionPersistenceTests : IDisposable
{
    private readonly string _directory;
    private readonly string _path;

    public ScheduledActionPersistenceTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "click-scheduler-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(_directory);
        _path = Path.Combine(_directory, "actions.json");
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static ScheduledAction NewAction(Trigger trigger, TargetSelector? target = null) => new(
        Id: Guid.NewGuid(),
        Name: "Klick auf Speichern",
        Enabled: true,
        Trigger: trigger,
        Target: target ?? DefaultTarget());

    private static TargetSelector DefaultTarget() => new(
        ProcessExecutableName: "notepad.exe",
        Window: new WindowSelector("Untitled - Notepad", WindowMatchMode.Exact, "Notepad"),
        Element: new ElementSelector(AutomationId: "SaveButton", Name: null, ControlType: "Button", ClassName: null),
        Ancestry: new[] { new AncestryStep("Pane", 2), new AncestryStep("Button", 0) });

    [Fact]
    public void Round_trip_preserves_a_once_trigger()
    {
        var action = NewAction(new OnceTrigger(new DateTime(2026, 1, 1, 9, 0, 0)));

        ActionStore.Save(_path, new[] { action });
        var trigger = Assert.IsType<OnceTrigger>(Assert.Single(ActionStore.Load(_path)).Trigger);

        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0), trigger.Instant);
    }

    [Fact]
    public void Round_trip_preserves_a_daily_trigger_and_its_weekday_set()
    {
        var weekdays = new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Wednesday };
        var action = NewAction(new DailyTrigger(new TimeOnly(9, 0), weekdays));

        ActionStore.Save(_path, new[] { action });
        var trigger = Assert.IsType<DailyTrigger>(Assert.Single(ActionStore.Load(_path)).Trigger);

        Assert.Equal(new TimeOnly(9, 0), trigger.Time);
        Assert.True(weekdays.SetEquals(trigger.Weekdays));
    }

    [Fact]
    public void Round_trip_preserves_an_interval_trigger_without_an_active_window()
    {
        var action = NewAction(new IntervalTrigger(15));

        ActionStore.Save(_path, new[] { action });
        var trigger = Assert.IsType<IntervalTrigger>(Assert.Single(ActionStore.Load(_path)).Trigger);

        Assert.Equal(15, trigger.IntervalMinutes);
        Assert.Null(trigger.Window);
    }

    [Fact]
    public void Round_trip_preserves_an_interval_trigger_with_an_active_window()
    {
        var window = new ActiveWindow(new TimeOnly(22, 0), new TimeOnly(2, 0));
        var action = NewAction(new IntervalTrigger(30, window));

        ActionStore.Save(_path, new[] { action });
        var trigger = Assert.IsType<IntervalTrigger>(Assert.Single(ActionStore.Load(_path)).Trigger);

        Assert.Equal(window, trigger.Window);
    }

    [Fact]
    public void Round_trip_preserves_a_window_selectors_regex_match_mode()
    {
        var target = DefaultTarget() with
        {
            Window = new WindowSelector("Untitled.*Notepad", WindowMatchMode.Regex, "Notepad"),
        };
        var action = NewAction(new OnceTrigger(DateTime.UtcNow), target);

        ActionStore.Save(_path, new[] { action });
        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.Equal(target.Window, loaded.Target.Window);
    }

    [Fact]
    public void Round_trip_preserves_the_ancestry_fallback_chain()
    {
        var action = NewAction(new OnceTrigger(DateTime.UtcNow));

        ActionStore.Save(_path, new[] { action });
        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.Equal(
            new[] { new AncestryStep("Pane", 2), new AncestryStep("Button", 0) },
            loaded.Target.Ancestry);
    }

    [Fact]
    public void Round_trip_preserves_the_cached_fallback()
    {
        var cached = new CachedFallback(new Rectangle(10, 20, 100, 40), new Point(60, 40));
        var target = DefaultTarget() with { Cached = cached };
        var action = NewAction(new OnceTrigger(DateTime.UtcNow), target);

        ActionStore.Save(_path, new[] { action });
        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.Equal(cached, loaded.Target.Cached);
    }

    [Fact]
    public void Round_trip_preserves_lastFired_and_fired()
    {
        var action = NewAction(new OnceTrigger(new DateTime(2026, 1, 1, 9, 0, 0))) with
        {
            LastFired = new DateTime(2026, 1, 1, 9, 0, 0),
            Fired = true,
        };

        ActionStore.Save(_path, new[] { action });
        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0), loaded.LastFired);
        Assert.True(loaded.Fired);
    }

    [Fact]
    public void Round_trip_preserves_a_successful_lastResult()
    {
        var action = NewAction(new OnceTrigger(new DateTime(2026, 1, 1, 9, 0, 0))) with
        {
            LastResult = new FireResult(new DateTime(2026, 1, 1, 9, 0, 1), Success: true, Message: "OK"),
        };

        ActionStore.Save(_path, new[] { action });
        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.Equal(new FireResult(new DateTime(2026, 1, 1, 9, 0, 1), true, "OK"), loaded.LastResult);
    }

    [Fact]
    public void Round_trip_preserves_a_failed_lastResult()
    {
        var action = NewAction(new OnceTrigger(new DateTime(2026, 1, 1, 9, 0, 0))) with
        {
            LastResult = new FireResult(new DateTime(2026, 1, 1, 9, 0, 1), Success: false, Message: "Element not found"),
        };

        ActionStore.Save(_path, new[] { action });
        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.Equal(new FireResult(new DateTime(2026, 1, 1, 9, 0, 1), false, "Element not found"), loaded.LastResult);
    }

    [Fact]
    public void Save_leaves_no_temp_file_behind_after_a_successful_write()
    {
        ActionStore.Save(_path, new[] { NewAction(new OnceTrigger(DateTime.UtcNow)) });

        Assert.True(File.Exists(_path));
        Assert.False(File.Exists(_path + ".tmp"));
    }

    [Fact]
    public void Save_overwrites_previously_saved_content()
    {
        ActionStore.Save(_path, new[] { NewAction(new OnceTrigger(DateTime.UtcNow)) });
        ActionStore.Save(_path, new[] { NewAction(new DailyTrigger(new TimeOnly(9, 0), new HashSet<DayOfWeek>())) });

        var loaded = Assert.Single(ActionStore.Load(_path));

        Assert.IsType<DailyTrigger>(loaded.Trigger);
    }

    [Fact]
    public void A_failed_write_does_not_corrupt_the_previously_saved_file()
    {
        ActionStore.Save(_path, new[] { NewAction(new OnceTrigger(DateTime.UtcNow)) });
        var before = File.ReadAllText(_path);

        DenyWritesTo(_directory);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() =>
                ActionStore.Save(_path, new[] { NewAction(new DailyTrigger(new TimeOnly(9, 0), new HashSet<DayOfWeek>())) }));
        }
        finally
        {
            AllowWritesTo(_directory);
        }

        Assert.Equal(before, File.ReadAllText(_path));
        Assert.False(File.Exists(_path + ".tmp"));
    }

    private static void DenyWritesTo(string directory) => Chmod(directory, "555");

    private static void AllowWritesTo(string directory) => Chmod(directory, "755");

    private static void Chmod(string directory, string mode)
    {
        using var process = System.Diagnostics.Process.Start("chmod", $"{mode} \"{directory}\"");
        process!.WaitForExit();
    }
}
