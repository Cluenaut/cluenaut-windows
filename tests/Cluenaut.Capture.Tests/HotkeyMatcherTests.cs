using Cluenaut.Capture.Input;
using Cluenaut.Shared;

namespace Cluenaut.Capture.Tests;

public sealed class HotkeyMatcherTests
{
    private const ushort F12 = 0x7B;
    private const ushort S = 0x53;

    private readonly HotkeyMatcher _matcher = new();
    private KeyModifiers _held = KeyModifiers.None;

    private bool Press(HotkeyChord? chord, ushort key, bool down = true) =>
        _matcher.IsPress(chord, key, down, () => _held);

    [Fact]
    public void FiresWhenTheKeyGoesDown()
    {
        Assert.True(Press(new HotkeyChord(F12), F12));
    }

    [Fact]
    public void FiresOnceWhileTheKeyIsHeld()
    {
        var chord = new HotkeyChord(F12);

        Assert.True(Press(chord, F12));
        Assert.False(Press(chord, F12));
        Assert.False(Press(chord, F12));
    }

    [Fact]
    public void FiresAgainAfterTheKeyIsReleased()
    {
        var chord = new HotkeyChord(F12);

        Press(chord, F12);
        Press(chord, F12, down: false);

        Assert.True(Press(chord, F12));
    }

    [Fact]
    public void NeverFiresOnTheReleaseOrOnAnotherKey()
    {
        var chord = new HotkeyChord(F12);

        Assert.False(Press(chord, F12, down: false));
        Assert.False(Press(chord, S));
        Assert.False(Press(chord, S, down: false));
    }

    [Fact]
    public void NeverFiresWithoutAChord()
    {
        Assert.False(Press(null, F12));
    }

    [Fact]
    public void FiresForACombinationWithExactlyItsModifiers()
    {
        _held = KeyModifiers.Control | KeyModifiers.Shift;

        Assert.True(Press(new HotkeyChord(S, KeyModifiers.Control | KeyModifiers.Shift), S));
    }

    [Theory]
    [InlineData(KeyModifiers.None)]
    [InlineData(KeyModifiers.Control)]
    [InlineData(KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt)]
    [InlineData(KeyModifiers.Alt)]
    public void DoesNotFireWithOtherModifiers(KeyModifiers held)
    {
        _held = held;

        Assert.False(Press(new HotkeyChord(S, KeyModifiers.Control | KeyModifiers.Shift), S));
    }

    [Fact]
    public void DoesNotFireForASingleKeyWhileAModifierIsHeld()
    {
        _held = KeyModifiers.Shift;

        Assert.False(Press(new HotkeyChord(F12), F12));
    }

    [Fact]
    public void ReadsTheModifiersOnlyWhenTheKeyGoesDown()
    {
        var reads = 0;
        var chord = new HotkeyChord(F12);

        _matcher.IsPress(chord, S, down: true, () => { reads++; return KeyModifiers.None; });
        _matcher.IsPress(chord, F12, down: false, () => { reads++; return KeyModifiers.None; });
        _matcher.IsPress(chord, F12, down: true, () => { reads++; return KeyModifiers.None; });

        Assert.Equal(1, reads);
    }

    [Theory]
    [InlineData(0x10)]
    [InlineData(0x11)]
    [InlineData(0x12)]
    [InlineData(0x5B)]
    [InlineData(0x5C)]
    [InlineData(0xA0)]
    [InlineData(0xA5)]
    [InlineData(0xFF)]
    [InlineData(0)]
    public void RefusesAModifierKeyAsTheKeyOfAChord(int key)
    {
        Assert.False(HotkeyChord.IsChoosable((ushort)key));
    }

    [Theory]
    [InlineData(F12)]
    [InlineData(S)]
    [InlineData(0x2C)]
    public void AcceptsOtherKeys(int key)
    {
        Assert.True(HotkeyChord.IsChoosable((ushort)key));
    }
}
