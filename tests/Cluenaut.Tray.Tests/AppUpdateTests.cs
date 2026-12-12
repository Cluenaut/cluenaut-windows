using Cluenaut.Tray.Update;

namespace Cluenaut.Tray.Tests;

public sealed class AppUpdateTests : IDisposable
{
    private static readonly Version Current = new(1, 0, 0, 0);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());

    public AppUpdateTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void OffersANewerVersion()
    {
        Assert.Equal(new Version(1, 2, 0), AppUpdate.Offer("1.2.0", Current));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a version")]
    [InlineData("1.0.0")]
    [InlineData("0.9.0")]
    [InlineData("1.2")]
    [InlineData("1.2.0.4")]
    public void OffersNothingElse(string? latest)
    {
        Assert.Null(AppUpdate.Offer(latest, Current));
    }

    [Fact]
    public void NamesTheFilesOfTheRelease()
    {
        var version = new Version(1, 2, 0);

        Assert.Equal("Cluenaut-1.2.0-win-x64-setup.exe", AppUpdate.SetupName(version));
        Assert.Equal(
            new Uri("https://github.com/Cluenaut/cluenaut-windows/releases/download/v1.2.0/Cluenaut-1.2.0-win-x64-setup.exe.sha256"),
            AppUpdate.ReleaseFile(version, AppUpdate.SetupName(version) + ".sha256"));
    }

    [Fact]
    public void ACopyWithoutTheUninstallerIsNotUpdatable()
    {
        Assert.False(AppUpdate.IsUpdatableCopy(_folder));
    }

    [Fact]
    public void AnInstalledCopyInAWritableFolderIsUpdatable()
    {
        File.WriteAllText(Path.Combine(_folder, AppUpdate.UninstallerName), "");

        Assert.True(AppUpdate.IsUpdatableCopy(_folder));
        Assert.Empty(Directory.GetFiles(_folder, ".write-test-*"));
    }

    [Fact]
    public void AMissingFolderIsNotUpdatable()
    {
        Assert.False(AppUpdate.IsUpdatableCopy(Path.Combine(_folder, "missing")));
    }

    [Fact]
    public void RunsTheInstallerSilentlyOverTheFolderOfTheProgram()
    {
        Assert.Equal(
            "/SILENT /SUPPRESSMSGBOXES /NORESTART /DIR=\"C:\\Users\\a b\\AppData\\Local\\Programs\\Cluenaut\"",
            AppUpdate.InstallerArguments("C:\\Users\\a b\\AppData\\Local\\Programs\\Cluenaut\\"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("C:\\")]
    [InlineData("relative\\folder")]
    [InlineData("C:\\a\"b")]
    [InlineData("C:\\a\nb")]
    public void PassesNoFolderThatCannotBePassedSafely(string folder)
    {
        Assert.Null(AppUpdate.InstallerArguments(folder));
    }
}
