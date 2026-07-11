using Xunit;

namespace ClickScheduler.App.Tests;

public sealed class UiAutomationPropertyTests
{
    [Fact]
    public void ReadOrDefault_returns_the_provider_value_when_supported()
    {
        var result = UiAutomationProperty.ReadOrDefault(() => "Save", string.Empty);

        Assert.Equal("Save", result);
    }

    [Fact]
    public void ReadOrDefault_returns_the_fallback_when_the_provider_rejects_the_property()
    {
        var result = UiAutomationProperty.ReadOrDefault<string>(
            () => throw new NotSupportedException("AutomationId is not supported"),
            string.Empty);

        Assert.Equal(string.Empty, result);
    }
}
