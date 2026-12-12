using Cluenaut.Shared;

namespace Cluenaut.Capture.Tests;

public sealed class KeyRecordingTests
{
    [Theory]
    [InlineData(0x10, KeyModifiers.Shift, "Shift+")]
    [InlineData(0x11, KeyModifiers.Control, "Ctrl+")]
    [InlineData(0xA2, KeyModifiers.Control, "Ctrl+")]
    [InlineData(0x5B, KeyModifiers.Windows, "Win+")]
    public void WaitsForTheKeyWhileOnlyModifiersAreHeld(int key, KeyModifiers held, string text)
    {
        var step = KeyRecording.Step((ushort)key, held);

        Assert.Equal(RecordingOutcome.Held, step.Outcome);
        Assert.Null(step.Chord);
        Assert.Equal(text, step.Text);
    }

    [Fact]
    public void ChoosesAKeyWithItsModifiers()
    {
        var step = KeyRecording.Step(0x53, KeyModifiers.Control | KeyModifiers.Shift);

        Assert.Equal(RecordingOutcome.Chosen, step.Outcome);
        Assert.Equal(new HotkeyChord(0x53, KeyModifiers.Control | KeyModifiers.Shift), step.Chord);
        Assert.Equal("Ctrl+Shift+S", step.Text);
    }

    [Fact]
    public void ChoosesAKeyAlone()
    {
        Assert.Equal(new HotkeyChord(0x7B), KeyRecording.Step(0x7B, KeyModifiers.None).Chord);
    }

    [Fact]
    public void CancelsOnEscapeAlone()
    {
        Assert.Equal(RecordingOutcome.Cancelled, KeyRecording.Step(0x1B, KeyModifiers.None).Outcome);
    }

    [Fact]
    public void AllowsEscapeWithAModifier()
    {
        var step = KeyRecording.Step(0x1B, KeyModifiers.Control);

        Assert.Equal(RecordingOutcome.Chosen, step.Outcome);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0xFF)]
    public void RefusesACodeThatIsNoKey(int key)
    {
        Assert.Equal(RecordingOutcome.Refused, KeyRecording.Step((ushort)key, KeyModifiers.None).Outcome);
    }
}
