using ClickScheduler.Core;
using Xunit;

namespace ClickScheduler.Core.Tests;

public class TargetSelectorTests
{
    [Fact]
    public void Constructing_a_regex_window_selector_with_an_invalid_pattern_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new WindowSelector("[unterminated", WindowMatchMode.Regex, "Notepad"));
    }

    [Fact]
    public void Constructing_a_regex_window_selector_with_a_valid_pattern_succeeds()
    {
        var selector = new WindowSelector("Untitled.*Notepad", WindowMatchMode.Regex, "Notepad");

        Assert.Equal(WindowMatchMode.Regex, selector.MatchMode);
        Assert.Equal("Untitled.*Notepad", selector.Name);
    }

    [Theory]
    [InlineData(WindowMatchMode.Exact)]
    [InlineData(WindowMatchMode.Contains)]
    public void Constructing_a_non_regex_window_selector_does_not_validate_the_pattern_as_regex(WindowMatchMode matchMode)
    {
        var selector = new WindowSelector("[unterminated", matchMode, "Notepad");

        Assert.Equal("[unterminated", selector.Name);
    }
}
