using System.Text.Json.Nodes;
using Cluenaut.Capture.Input;
using Cluenaut.Shared;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

/// <summary>Uses its own temporary folder, never the real settings.</summary>
public sealed class SettingsFileTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());

    private SettingsFile File => new(Path.Combine(_folder, "settings.json"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void UsesTheDefaultFolderAndLimitsAtFirst()
    {
        Assert.Null(File.ReadCapturesFolder());
        Assert.Equal((200, 1000), File.ReadCaptureLimits());
    }

    [Fact]
    public void RemembersTheCapturesFolderAndTheLimits()
    {
        File.SaveCapturesFolder(@"D:\Captures");
        File.SaveCaptureLimits(50, 300);

        Assert.Equal(@"D:\Captures", File.ReadCapturesFolder());
        Assert.Equal((50, 300), File.ReadCaptureLimits());
    }

    [Fact]
    public void ReturnsToTheDefaultFolder()
    {
        File.SaveCapturesFolder(@"D:\Captures");

        File.SaveCapturesFolder(null);

        Assert.Null(File.ReadCapturesFolder());
    }

    [Theory]
    [InlineData("0", "0")]
    [InlineData("-5", "-5")]
    [InlineData("201", "1001")]
    [InlineData("\"many\"", "\"big\"")]
    public void LimitsOnlyGoDownFromTheDefaults(string captures, string megabytes)
    {
        System.IO.Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(
            Path.Combine(_folder, "settings.json"),
            "{\"max_captures\":" + captures + ",\"max_megabytes\":" + megabytes + "}");

        Assert.Equal((200, 1000), File.ReadCaptureLimits());
    }

    [Theory]
    [InlineData("captures")]
    [InlineData("")]
    [InlineData("42")]
    public void IgnoresAFolderThatIsNotAbsolute(string folder)
    {
        System.IO.Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(Path.Combine(_folder, "settings.json"), "{\"captures_folder\":\"" + folder + "\"}");

        Assert.Null(File.ReadCapturesFolder());
    }

    [Fact]
    public void KeepsOriginalAsTheDefaultHeight()
    {
        Assert.Null(File.ReadMaxHeight());
    }

    [Theory]
    [InlineData(2160)]
    [InlineData(1440)]
    [InlineData(1080)]
    [InlineData(720)]
    public void RemembersTheMaximumHeight(int height)
    {
        File.SaveMaxHeight(height);

        Assert.Equal(height, File.ReadMaxHeight());
    }

    [Fact]
    public void ReturnsToOriginal()
    {
        File.SaveMaxHeight(720);

        File.SaveMaxHeight(null);

        Assert.Null(File.ReadMaxHeight());
    }

    [Theory]
    [InlineData("1000")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("\"tall\"")]
    public void IgnoresAHeightThatIsNotOneOfTheChoices(string value)
    {
        System.IO.Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(Path.Combine(_folder, "settings.json"), "{\"max_height\":" + value + "}");

        Assert.Null(File.ReadMaxHeight());
    }

    [Fact]
    public void RemembersTheAccountAndKeepsTheOtherSettings()
    {
        File.SaveHotkey(new HotkeyChord(0x7B));

        File.SaveAccount("a@example.com");

        Assert.Equal("a@example.com", File.ReadAccount());
        Assert.NotNull(File.ReadHotkey());
    }

    [Fact]
    public void ForgetsTheAccount()
    {
        File.SaveAccount("a@example.com");

        File.SaveAccount(null);

        Assert.Null(File.ReadAccount());
    }

    [Fact]
    public void KnowsNoAccountAtFirst()
    {
        Assert.Null(File.ReadAccount());
    }

    [Fact]
    public void HoldsNothingAtFirst()
    {
        Assert.Null(File.ReadHotkey());
    }

    [Fact]
    public void ReadsBackTheHotkey()
    {
        File.SaveHotkey(new HotkeyChord(0x53, KeyModifiers.Control | KeyModifiers.Shift));

        Assert.Equal(new HotkeyChord(0x53, KeyModifiers.Control | KeyModifiers.Shift), File.ReadHotkey());
    }

    [Fact]
    public void DropsTheUploadOptionsEarlierVersionsSaved()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File.Path, """{"upload_options": {"max_pixels": 1}}""");

        File.SaveHotkey(new HotkeyChord(0x7B));

        var root = JsonNode.Parse(System.IO.File.ReadAllText(File.Path))!.AsObject();
        Assert.False(root.ContainsKey("upload_options"));
        Assert.NotNull(root["hotkey"]);
    }

    [Fact]
    public void KeepsEntriesItDoesNotKnow()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File.Path, """{"future": {"a": 1}}""");

        File.SaveHotkey(new HotkeyChord(0x7B));

        var root = JsonNode.Parse(System.IO.File.ReadAllText(File.Path))!.AsObject();
        Assert.Equal(1, (int)root["future"]!["a"]!);
        Assert.NotNull(root["hotkey"]);
    }

    [Theory]
    [InlineData("""{"hotkey": {"key": 0, "modifiers": 0}}""")]
    [InlineData("""{"hotkey": {"key": 17, "modifiers": 0}}""")]
    [InlineData("""{"hotkey": {"key": 255, "modifiers": 0}}""")]
    [InlineData("""{"hotkey": {"key": 300, "modifiers": 0}}""")]
    [InlineData("""{"hotkey": {"key": 123, "modifiers": 16}}""")]
    [InlineData("""{"hotkey": {"key": 123, "modifiers": -1}}""")]
    [InlineData("""{"hotkey": {"key": 123}}""")]
    [InlineData("""{"hotkey": {"key": "F12", "modifiers": 0}}""")]
    [InlineData("""{"hotkey": 123}""")]
    [InlineData("""{"hotkey": null}""")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("")]
    public void IgnoresASavedHotkeyThatCannotBeUsed(string content)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File.Path, content);

        Assert.Null(File.ReadHotkey());
    }

    [Fact]
    public void ReplacesADamagedFileWhenSaving()
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File.Path, "not json");

        File.SaveHotkey(new HotkeyChord(0x7B));

        Assert.Equal(new HotkeyChord(0x7B), File.ReadHotkey());
    }

    [Fact]
    public void IsOffByDefaultAndRemembersTheLauncherRule()
    {
        Assert.False(File.ReadOnlyWithLauncher());

        File.SaveOnlyWithLauncher(true);
        Assert.True(File.ReadOnlyWithLauncher());

        File.SaveOnlyWithLauncher(false);
        Assert.False(File.ReadOnlyWithLauncher());
    }

    [Fact]
    public void KeepsTheHotkeyWhenTheLauncherRuleChanges()
    {
        File.SaveHotkey(new HotkeyChord(0x7C));
        File.SaveOnlyWithLauncher(true);

        Assert.Equal(new HotkeyChord(0x7C), File.ReadHotkey());
    }

    [Theory]
    [InlineData("""{"only_with_launcher": "yes"}""")]
    [InlineData("""{"only_with_launcher": 1}""")]
    [InlineData("not json")]
    public void TreatsAnUnusableLauncherRuleAsOff(string content)
    {
        Directory.CreateDirectory(_folder);
        System.IO.File.WriteAllText(File.Path, content);

        Assert.False(File.ReadOnlyWithLauncher());
    }

    [Fact]
    public void LeavesNoTemporaryFileBehind()
    {
        File.SaveHotkey(new HotkeyChord(0x7B));
        File.SaveHotkey(new HotkeyChord(0x7A));

        Assert.Equal([File.Path], Directory.GetFiles(_folder));
    }
}
