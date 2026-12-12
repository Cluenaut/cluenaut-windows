namespace Cluenaut.Tray.Tests;

public sealed class GameLaunchersTests
{
    [Theory]
    [InlineData("steam")]
    [InlineData("Steam")]
    [InlineData("EpicGamesLauncher")]
    [InlineData("epicgameslauncher")]
    [InlineData("GalaxyClient")]
    public void RecognisesTheLaunchers(string name)
    {
        Assert.True(GameLaunchers.AnyRunning(["explorer", name, "chrome"]));
    }

    [Theory]
    [InlineData("steamwebhelper")]
    [InlineData("Satisfactory")]
    [InlineData("notepad")]
    public void IgnoresOtherPrograms(string name)
    {
        Assert.False(GameLaunchers.AnyRunning([name]));
    }

    [Fact]
    public void NothingRunningMeansNoLauncher()
    {
        Assert.False(GameLaunchers.AnyRunning([]));
    }
}
