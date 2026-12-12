using Cluenaut.Shared;

namespace Cluenaut.Capture.Tests;

public sealed class CaptureHeightTests
{
    [Fact]
    public void AcceptsOriginalAndEachOfTheChoices()
    {
        Assert.True(CaptureHeight.IsChoice(null));

        foreach (var height in CaptureHeight.Choices)
        {
            Assert.True(CaptureHeight.IsChoice(height), $"{height}");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1080)]
    [InlineData(1000)]
    [InlineData(4320)]
    public void RefusesAnyOtherHeight(int height)
    {
        Assert.False(CaptureHeight.IsChoice(height));
    }

    [Fact]
    public void ListsTheChoicesFromTheTallestToTheShortest()
    {
        Assert.Equal(CaptureHeight.Choices.OrderByDescending(h => h), CaptureHeight.Choices);
    }
}
