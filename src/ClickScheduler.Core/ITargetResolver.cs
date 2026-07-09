namespace ClickScheduler.Core;

public interface ITargetResolver
{
    ResolveResult Resolve(TargetSelector target);
}

public sealed record ResolveResult
{
    public bool Found { get; }
    public Point Point { get; }
    public string Reason { get; }

    private ResolveResult(bool found, Point point, string reason)
    {
        Found = found;
        Point = point;
        Reason = reason;
    }

    public static ResolveResult Success(Point point) => new(true, point, reason: string.Empty);

    public static ResolveResult NotFound(string reason) => new(false, default, reason);
}
