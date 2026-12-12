using Cluenaut.Capture.Programs;

namespace Cluenaut.Capture.Tests;

public sealed class SteamLibraryTests
{
    private const string Library = @"D:\SteamLibrary\steamapps";

    private const string Witcher = """
        "AppState"
        {
        	"appid"		"292030"
        	"Universe"		"1"
        	"name"		"The Witcher® 3: Wild Hunt"
        	"installdir"		"The Witcher 3"
        	"StateFlags"		"4"
        	"UserConfig"
        	{
        		"language"		"english"
        	}
        }
        """;

    private const string Other = """
        "AppState"
        {
        	"appid"		"1"
        	"name"		"Another game"
        	"installdir"		"Another"
        }
        """;

    private static string? Find(string path, params (string Name, string Text)[] files) =>
        SteamLibrary.Find(
            path,
            steamApps => string.Equals(steamApps, Library, StringComparison.OrdinalIgnoreCase) ? files.Select(f => $@"{Library}\{f.Name}") : [],
            file => files.FirstOrDefault(f => $@"{Library}\{f.Name}" == file).Text);

    [Fact]
    public void FindsTheTitleOfTheGameWhoseFolderTheExecutableIsIn()
    {
        var title = Find(
            @"D:\SteamLibrary\steamapps\common\The Witcher 3\bin\x64_dx12\witcher3.exe",
            ("appmanifest_1.acf", Other),
            ("appmanifest_292030.acf", Witcher));

        Assert.Equal("The Witcher® 3: Wild Hunt", title);
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\the witcher 3\witcher3.exe")]
    [InlineData(@"D:\SteamLibrary\STEAMAPPS\COMMON\The Witcher 3\witcher3.exe")]
    [InlineData("D:/SteamLibrary/steamapps/common/The Witcher 3/witcher3.exe")]
    public void IgnoresCaseAndSlashDirection(string path)
    {
        Assert.Equal("The Witcher® 3: Wild Hunt", Find(path, ("appmanifest_292030.acf", Witcher)));
    }

    [Theory]
    [InlineData(@"C:\Games\The Witcher 3\witcher3.exe")]
    [InlineData(@"D:\SteamLibrary\steamapps\common\The Witcher 3")]
    [InlineData(@"D:\SteamLibrary\steamapps\common\")]
    [InlineData(@"D:\SteamLibrary\steamapps\workshop\The Witcher 3\witcher3.exe")]
    public void FindsNothingOutsideAGamesFolderInTheLibrary(string path)
    {
        Assert.Null(Find(path, ("appmanifest_292030.acf", Witcher)));
    }

    [Fact]
    public void FindsNothingForAGameWithNoManifest()
    {
        Assert.Null(Find(@"D:\SteamLibrary\steamapps\common\Unknown\game.exe", ("appmanifest_1.acf", Other)));
    }

    [Fact]
    public void SkipsManifestsThatCannotBeReadOrParsed()
    {
        var title = Find(
            @"D:\SteamLibrary\steamapps\common\The Witcher 3\witcher3.exe",
            ("appmanifest_2.acf", "\"AppState\" { \"name\" "),
            ("appmanifest_3.acf", "not a manifest }"),
            ("appmanifest_292030.acf", Witcher));

        Assert.Equal("The Witcher® 3: Wild Hunt", title);
    }

    [Fact]
    public void FindsNothingWhenTheManifestHasNoName()
    {
        var manifest = "\"AppState\" { \"installdir\" \"The Witcher 3\" }";

        Assert.Null(Find(@"D:\SteamLibrary\steamapps\common\The Witcher 3\witcher3.exe", ("appmanifest_1.acf", manifest)));
    }

    [Fact]
    public void ReadsEscapedCharactersAndComments()
    {
        var manifest = "// a comment\n\"AppState\" { \"name\" \"A \\\"quoted\\\" game\" \"installdir\" \"Quoted\" }";

        Assert.Equal("A \"quoted\" game", Find(@"D:\SteamLibrary\steamapps\common\Quoted\q.exe", ("appmanifest_1.acf", manifest)));
    }

    [Fact]
    public void ReadsFromTheDiskAndFindsNothingWhereThereIsNoLibrary()
    {
        Assert.Null(SteamLibrary.FindOnDisk(@"Z:\nowhere\steamapps\common\Game\game.exe"));
    }
}
