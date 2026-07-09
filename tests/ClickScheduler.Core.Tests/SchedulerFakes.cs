using ClickScheduler.Core;

namespace ClickScheduler.Core.Tests;

internal sealed class FakeTargetResolver : ITargetResolver
{
    private readonly Func<TargetSelector, ResolveResult> _resolve;

    public FakeTargetResolver(Func<TargetSelector, ResolveResult> resolve) => _resolve = resolve;

    public int CallCount { get; private set; }

    public List<string> ResolvedLabels { get; } = new();

    public static FakeTargetResolver AlwaysFound(Point point) => new(_ => ResolveResult.Success(point));

    public static FakeTargetResolver AlwaysNotFound(string reason) => new(_ => ResolveResult.NotFound(reason));

    public ResolveResult Resolve(TargetSelector target)
    {
        CallCount++;
        ResolvedLabels.Add(target.ProcessExecutableName);
        return _resolve(target);
    }
}

internal sealed class FakeClicker : IClicker
{
    private readonly Func<Point, ClickResult> _click;

    public FakeClicker(Func<Point, ClickResult> click) => _click = click;

    public int CallCount { get; private set; }

    public static FakeClicker AlwaysSucceeds() => new(_ => ClickResult.Ok());

    public static FakeClicker AlwaysFails(string reason) => new(_ => ClickResult.Failed(reason));

    public ClickResult Click(Point point)
    {
        CallCount++;
        return _click(point);
    }
}
