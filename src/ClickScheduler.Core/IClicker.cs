namespace ClickScheduler.Core;

public interface IClicker
{
    ClickResult Click(Point point);
}

public sealed record ClickResult
{
    public bool Success { get; }
    public string Reason { get; }

    private ClickResult(bool success, string reason)
    {
        Success = success;
        Reason = reason;
    }

    public static ClickResult Ok() => new(true, reason: string.Empty);

    public static ClickResult Failed(string reason) => new(false, reason);
}
