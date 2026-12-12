namespace Cluenaut.Tray.Tests;

public sealed class TrayIconTests
{
    [Theory]
    [InlineData("tray.ico")]
    [InlineData("tray-problem.ico")]
    public void TheIconsAreBuiltIn(string name)
    {
        using var icon = TrayIcon.Load(name);

        Assert.True(icon.Width >= 16);
    }
}
