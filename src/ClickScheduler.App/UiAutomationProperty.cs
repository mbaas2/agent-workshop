namespace ClickScheduler.App;

internal static class UiAutomationProperty
{
    public static T ReadOrDefault<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
