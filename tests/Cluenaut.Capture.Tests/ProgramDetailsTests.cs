using Cluenaut.Capture.Programs;

namespace Cluenaut.Capture.Tests;

public sealed class ProgramDetailsTests
{
    private const string Path = @"C:\Games\The Witcher 3\bin\x64_dx12\witcher3.exe";

    [Fact]
    public void UsesTheProductNameAndTheFileName()
    {
        var actual = ProgramDetails.Describe(Path, _ => "The Witcher 3", "Window");

        Assert.Equal(new ProgramDetails("The Witcher 3", "witcher3.exe"), actual);
    }

    [Fact]
    public void ReadsTheVersionInformationOfTheExecutable()
    {
        string? read = null;

        ProgramDetails.Describe(Path, path => read = path, "Window");

        Assert.Equal(Path, read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void UsesTheFileNameWithoutExtensionWhenThereIsNoProductName(string? productName)
    {
        var actual = ProgramDetails.Describe(Path, _ => productName, "Window");

        Assert.Equal(new ProgramDetails("witcher3", "witcher3.exe"), actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void UsesTheWindowTitleWhenTheExecutableIsUnknown(string? path)
    {
        var actual = ProgramDetails.Describe(path, _ => "Never read", "Queen's Domain  ");

        Assert.Equal(new ProgramDetails("Queen's Domain", null), actual);
    }

    [Fact]
    public void GivesATitleToAWindowThatTellsNothing()
    {
        var actual = ProgramDetails.Describe(null, _ => null, "  ");

        Assert.Equal(new ProgramDetails("Unknown program", null), actual);
    }

    [Fact]
    public void ShortensALongTitle()
    {
        var actual = ProgramDetails.Describe(Path, _ => new string('a', 101), "Window");

        Assert.Equal(new string('a', ProgramDetails.MaxTitleLength), actual.ExecutableTitle);
    }

    [Fact]
    public void CountsCharactersAsCodePointsAndCutsNoneInHalf()
    {
        // Each of these takes two UTF-16 units.
        var title = string.Concat(Enumerable.Repeat("🎮", 101));

        var actual = ProgramDetails.Describe(null, _ => null, title);

        Assert.Equal(string.Concat(Enumerable.Repeat("🎮", 100)), actual.ExecutableTitle);
    }

    [Fact]
    public void LeavesNoSpaceAtTheEndOfAShortenedTitle()
    {
        var actual = ProgramDetails.Describe(null, _ => null, new string('a', 99) + " b");

        Assert.Equal(new string('a', 99), actual.ExecutableTitle);
    }

    [Fact]
    public void AddsTheSteamTitleOfTheExecutable()
    {
        var actual = ProgramDetails.Describe(Path, _ => "The Witcher 3", "Window", _ => "The Witcher 3: Wild Hunt");

        Assert.Equal(new ProgramDetails("The Witcher 3", "witcher3.exe", "The Witcher 3: Wild Hunt"), actual);
    }

    [Fact]
    public void GivesTheFullPathToTheSteamLookup()
    {
        string? asked = null;

        ProgramDetails.Describe(Path, _ => null, "Window", path => asked = path);

        Assert.Equal(Path, asked);
    }

    [Fact]
    public void ShortensTheSteamTitleToTheMaximumLength()
    {
        var actual = ProgramDetails.Describe(Path, _ => "Game", "Window", _ => new string('x', 150));

        Assert.Equal(ProgramDetails.MaxTitleLength, actual.SteamTitle!.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void LeavesOutAnEmptySteamTitle(string? found)
    {
        Assert.Null(ProgramDetails.Describe(Path, _ => "Game", "Window", _ => found).SteamTitle);
    }

    [Fact]
    public void DoesNotLookForASteamTitleWithoutAnExecutable()
    {
        var asked = false;

        var actual = ProgramDetails.Describe(null, _ => null, "Window", _ => { asked = true; return "x"; });

        Assert.False(asked);
        Assert.Null(actual.SteamTitle);
    }
}
