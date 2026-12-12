namespace Cluenaut.Tray.Tests;

public sealed class QuitWarningTests
{
    [Theory]
    [InlineData(1, "1 capture is still being taken and will be lost. Quit anyway?")]
    [InlineData(3, "3 captures are still being taken and will be lost. Quit anyway?")]
    public void SaysHowManyCapturesWillBeLost(int captures, string expected)
    {
        Assert.Equal(expected, QuitWarning.Message(captures));
    }
}
