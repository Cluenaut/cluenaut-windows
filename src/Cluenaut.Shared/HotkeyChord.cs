namespace Cluenaut.Shared;

/// <summary>Modifier keys. The values are those Windows gives them in <c>RegisterHotKey</c>.</summary>
[Flags]
public enum KeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>A key, with the modifier keys held down with it.</summary>
/// <param name="VirtualKey">A Windows virtual-key code that is not a modifier key.</param>
public sealed record HotkeyChord(ushort VirtualKey, KeyModifiers Modifiers = KeyModifiers.None)
{
    private const ushort Shift = 0x10;
    private const ushort Control = 0x11;
    private const ushort Alt = 0x12;
    private const ushort LeftWindows = 0x5B;
    private const ushort RightWindows = 0x5C;

    // Reported by Raw Input for the extra keys of some keyboards, and by Windows for no key at all.
    private const ushort NoKey = 0xFF;

    /// <summary>Whether a key can be the key of a chord: a modifier key cannot, alone.</summary>
    public static bool IsChoosable(ushort virtualKey) =>
        virtualKey is not (0 or NoKey or Shift or Control or Alt or LeftWindows or RightWindows)
        // The left and right variants of Shift, Control and Alt.
        && virtualKey is not (>= 0xA0 and <= 0xA5);
}

/// <summary>
/// Decides when key events make a press of a chord. Pure, so that it is tested without Windows: the
/// modifier keys come from a function.
/// </summary>
public sealed class HotkeyMatcher
{
    private bool _held;

    /// <summary>
    /// Whether an event is the chord's key going down, with exactly the chord's modifier keys held. Holding
    /// the key counts once.
    /// </summary>
    /// <param name="chord">The chord to watch for, or null for none.</param>
    /// <param name="modifiers">Reads the modifier keys held now; called only for a key going down.</param>
    public bool IsPress(HotkeyChord? chord, ushort virtualKey, bool down, Func<KeyModifiers> modifiers)
    {
        if (chord is null || virtualKey != chord.VirtualKey)
        {
            return false;
        }

        if (!down)
        {
            _held = false;

            return false;
        }

        var wasHeld = _held;
        _held = true;

        return !wasHeld && modifiers() == chord.Modifiers;
    }
}
