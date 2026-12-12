namespace Cluenaut.Shared;

public enum RecordingOutcome
{
    /// <summary>Only modifier keys so far: wait for the key.</summary>
    Held,

    /// <summary>The user chose a chord.</summary>
    Chosen,

    /// <summary>The user pressed Escape alone: keep the old key.</summary>
    Cancelled,

    /// <summary>The key cannot take captures.</summary>
    Refused,
}

/// <param name="Text">What to show while recording, for example "Ctrl+" or "Ctrl+Shift+S".</param>
public readonly record struct RecordingStep(RecordingOutcome Outcome, HotkeyChord? Chord, string Text);

/// <summary>What each key press means while the user records a new capture key. Pure, so it is tested.</summary>
public static class KeyRecording
{
    private const ushort Escape = 0x1B;

    public static RecordingStep Step(ushort virtualKey, KeyModifiers held)
    {
        if (!HotkeyChord.IsChoosable(virtualKey))
        {
            // A modifier key, or a code that is no key.
            return virtualKey is 0 or 0xFF
                ? new RecordingStep(RecordingOutcome.Refused, null, "That key cannot be used.")
                : new RecordingStep(RecordingOutcome.Held, null, HotkeyText.Partial(held));
        }

        if (virtualKey == Escape && held == KeyModifiers.None)
        {
            return new RecordingStep(RecordingOutcome.Cancelled, null, "");
        }

        var chord = new HotkeyChord(virtualKey, held);

        return new RecordingStep(RecordingOutcome.Chosen, chord, HotkeyText.Format(chord));
    }
}
