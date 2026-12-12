using Cluenaut.Capture.Input;
using Cluenaut.Shared;

namespace Cluenaut.Capture.Tests;

public sealed class HotkeyTextTests
{
    [Theory]
    [InlineData(0x7B, KeyModifiers.None, "F12")]
    [InlineData(0x70, KeyModifiers.None, "F1")]
    [InlineData(0x87, KeyModifiers.None, "F24")]
    [InlineData(0x53, KeyModifiers.Control | KeyModifiers.Shift, "Ctrl+Shift+S")]
    [InlineData(0x2C, KeyModifiers.Alt, "Alt+Print Screen")]
    [InlineData(0x35, KeyModifiers.None, "5")]
    [InlineData(0x63, KeyModifiers.None, "Num 3")]
    [InlineData(0xC0, KeyModifiers.Windows, "Win+`")]
    [InlineData(0xB3, KeyModifiers.None, "Play/Pause")]
    [InlineData(0xAF, KeyModifiers.Control, "Ctrl+Volume Up")]
    [InlineData(0xE8, KeyModifiers.None, "Key 0xE8")]
    public void WritesAChord(int key, KeyModifiers modifiers, string expected)
    {
        Assert.Equal(expected, HotkeyText.Format(new HotkeyChord((ushort)key, modifiers)));
    }

    [Fact]
    public void ListsTheModifiersInOneOrder()
    {
        var all = KeyModifiers.Windows | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Control;

        Assert.Equal("Ctrl+Alt+Shift+Win+A", HotkeyText.Format(new HotkeyChord(0x41, all)));
    }

    [Theory]
    [InlineData(KeyModifiers.None, "")]
    [InlineData(KeyModifiers.Control, "Ctrl+")]
    [InlineData(KeyModifiers.Control | KeyModifiers.Alt, "Ctrl+Alt+")]
    public void WritesTheModifiersHeldSoFar(KeyModifiers modifiers, string expected)
    {
        Assert.Equal(expected, HotkeyText.Partial(modifiers));
    }

    [Fact]
    public void GivesEveryKeyOfTheKeyboardADistinctName()
    {
        var names = Enumerable.Range(1, 254).Select(key => HotkeyText.KeyName((ushort)key)).ToList();

        Assert.All(names, name => Assert.False(string.IsNullOrWhiteSpace(name)));
        // Keys with a name of their own are told apart: no two share one.
        var known = names.Where(name => !name.StartsWith("Key 0x", StringComparison.Ordinal)).ToList();
        Assert.Equal(known.Count, known.Distinct().Count());
    }

    [Fact]
    public void WarnsAboutF12AloneBecauseSteamUsesIt()
    {
        Assert.Contains("Steam", HotkeyText.Warning(new HotkeyChord(0x7B))!);
    }

    [Fact]
    public void WarnsThatAltF4WouldCloseTheProgram()
    {
        Assert.Contains("closes the program", HotkeyText.Warning(new HotkeyChord(0x73, KeyModifiers.Alt))!);
    }

    [Fact]
    public void WarnsAboutWindowsCombinations()
    {
        Assert.Contains("Windows keeps", HotkeyText.Warning(new HotkeyChord(0x53, KeyModifiers.Windows))!);
    }

    [Fact]
    public void WarnsAboutPrintScreen()
    {
        Assert.Contains("Print Screen", HotkeyText.Warning(new HotkeyChord(0x2C))!);
    }

    [Theory]
    [InlineData(0x53, "Ctrl+S")]
    [InlineData(0x43, "Ctrl+C")]
    public void WarnsAboutCommonShortcuts(int key, string name)
    {
        Assert.Contains(name + " is a common shortcut", HotkeyText.Warning(new HotkeyChord((ushort)key, KeyModifiers.Control))!);
    }

    [Theory]
    [InlineData(0x70)]
    [InlineData(0x74)]
    [InlineData(0x7A)]
    public void WarnsAboutFunctionKeysProgramsUse(int key)
    {
        Assert.Contains("help, refresh or full screen", HotkeyText.Warning(new HotkeyChord((ushort)key))!);
    }

    [Theory]
    [InlineData(0x53, KeyModifiers.None)]
    [InlineData(0x53, KeyModifiers.Shift)]
    [InlineData(0x20, KeyModifiers.None)]
    [InlineData(0x25, KeyModifiers.None)]
    [InlineData(0x65, KeyModifiers.None)]
    [InlineData(0xBA, KeyModifiers.None)]
    public void WarnsAboutEverydayKeys(int key, KeyModifiers modifiers)
    {
        Assert.Contains("also use", HotkeyText.Warning(new HotkeyChord((ushort)key, modifiers))!);
    }

    [Fact]
    public void SuggestsQuietKeysWithEveryWarning()
    {
        Assert.Contains("Scroll Lock", HotkeyText.Warning(new HotkeyChord(0x53))!);
        Assert.Contains("Scroll Lock", HotkeyText.Warning(new HotkeyChord(0x7B))!);
    }

    [Theory]
    [InlineData(0x7B, KeyModifiers.Control)]
    [InlineData(0x7C, KeyModifiers.None)]
    [InlineData(0x87, KeyModifiers.None)]
    [InlineData(0x91, KeyModifiers.None)]
    [InlineData(0x13, KeyModifiers.None)]
    [InlineData(0xB3, KeyModifiers.None)]
    [InlineData(0x53, KeyModifiers.Control | KeyModifiers.Alt)]
    [InlineData(0x53, KeyModifiers.Control | KeyModifiers.Shift)]
    [InlineData(0x4D, KeyModifiers.Control)]
    public void WarnsAboutNothingElse(int key, KeyModifiers modifiers)
    {
        Assert.Null(HotkeyText.Warning(new HotkeyChord((ushort)key, modifiers)));
    }
}
