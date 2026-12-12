namespace Cluenaut.Shared;

/// <summary>
/// How a hotkey is written for the user, and what to warn about when they choose one. A plain table of
/// virtual-key codes, so that every program of the app writes a key the same way.
/// </summary>
public static class HotkeyText
{
    private const ushort F12 = 0x7B;

    /// <summary>For example "Ctrl+Shift+F12".</summary>
    public static string Format(HotkeyChord chord) => Partial(chord.Modifiers) + KeyName(chord.VirtualKey);

    /// <summary>The modifier keys held so far, written like a chord that is not finished, such as "Ctrl+".</summary>
    public static string Partial(KeyModifiers modifiers)
    {
        var text = "";

        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            text += "Ctrl+";
        }

        if (modifiers.HasFlag(KeyModifiers.Alt))
        {
            text += "Alt+";
        }

        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            text += "Shift+";
        }

        if (modifiers.HasFlag(KeyModifiers.Windows))
        {
            text += "Win+";
        }

        return text;
    }

    private const string QuietChoices = " Quiet choices: Scroll Lock, Pause, F13 to F24, or Ctrl+Alt with a letter.";

    /// <summary>
    /// A warning about a key that other programs use too, or null. The key always reaches the program in front,
    /// as it does with Steam: the app never takes it away, so what the key usually does happens as well.
    /// </summary>
    public static string? Warning(HotkeyChord chord)
    {
        var key = chord.VirtualKey;
        var modifiers = chord.Modifiers;
        var name = Format(chord);
        var plainOrShift = (modifiers & ~KeyModifiers.Shift) == KeyModifiers.None;

        // The most harmful first: this one would close the game.
        if (key == F4 && modifiers.HasFlag(KeyModifiers.Alt))
        {
            return "Alt+F4 closes the program in front, and it still would." + QuietChoices;
        }

        if (modifiers.HasFlag(KeyModifiers.Windows))
        {
            return "Windows keeps most Win combinations for itself, so " + name + " may do something else too."
                + QuietChoices;
        }

        if (key == F12 && modifiers == KeyModifiers.None)
        {
            return "Steam also uses F12 for its own screenshots, and browsers open their developer tools with it, "
                + "so each press would also do that." + QuietChoices;
        }

        if (key == PrintScreen)
        {
            return "Windows also uses Print Screen for its own screenshots, so both would take one." + QuietChoices;
        }

        if (modifiers == KeyModifiers.Control && CommonShortcutLetters.Contains((char)key) && key is >= 0x41 and <= 0x5A)
        {
            return name + " is a common shortcut, so programs would act on it as well." + QuietChoices;
        }

        if (modifiers == KeyModifiers.None && key is 0x70 or 0x72 or 0x74 or 0x79 or 0x7A)
        {
            return name + " has a use in many programs, such as help, refresh or full screen, "
                + "so each press would also do that." + QuietChoices;
        }

        if (plainOrShift && IsEverydayKey(key))
        {
            return "Programs and games also use " + name + ", so each press would also do its usual action."
                + QuietChoices;
        }

        return null;
    }

    private const ushort F4 = 0x73;
    private const ushort PrintScreen = 0x2C;
    private const string CommonShortcutLetters = "ACVXZYSWTNPFQRO";

    // Typing, movement and editing keys, and the numeric keypad: with no Ctrl or Alt, they are used everywhere.
    private static bool IsEverydayKey(ushort key) =>
        key is >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A // digits and letters
            or >= 0x60 and <= 0x6F // numeric keypad
            or 0x08 or 0x09 or 0x0D or 0x1B or 0x20 // Backspace, Tab, Enter, Escape, Space
            or >= 0x21 and <= 0x28 // Page Up to Down arrow
            or 0x2D or 0x2E // Insert, Delete
            or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDE; // punctuation


    public static string KeyName(ushort virtualKey) => virtualKey switch
    {
        // Digits and letters have the code of their character.
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)virtualKey).ToString(),
        >= 0x60 and <= 0x69 => $"Num {virtualKey - 0x60}",
        >= 0x70 and <= 0x87 => $"F{virtualKey - 0x6F}",
        0x08 => "Backspace",
        0x09 => "Tab",
        0x0D => "Enter",
        0x13 => "Pause",
        0x14 => "Caps Lock",
        0x1B => "Escape",
        0x20 => "Space",
        0x21 => "Page Up",
        0x22 => "Page Down",
        0x23 => "End",
        0x24 => "Home",
        0x25 => "Left",
        0x26 => "Up",
        0x27 => "Right",
        0x28 => "Down",
        0x2C => "Print Screen",
        0x2D => "Insert",
        0x2E => "Delete",
        0x6A => "Num *",
        0x6B => "Num +",
        0x6D => "Num -",
        0x6E => "Num .",
        0x6F => "Num /",
        0x90 => "Num Lock",
        0x91 => "Scroll Lock",
        0xA6 => "Browser Back",
        0xA7 => "Browser Forward",
        0xA8 => "Browser Refresh",
        0xA9 => "Browser Stop",
        0xAA => "Browser Search",
        0xAB => "Browser Favorites",
        0xAC => "Browser Home",
        0xAD => "Volume Mute",
        0xAE => "Volume Down",
        0xAF => "Volume Up",
        0xB0 => "Next Track",
        0xB1 => "Previous Track",
        0xB2 => "Stop Media",
        0xB3 => "Play/Pause",
        0xB4 => "Mail",
        0xB5 => "Media Select",
        0xB6 => "App 1",
        0xB7 => "App 2",
        0xBA => ";",
        0xBB => "=",
        0xBC => ",",
        0xBD => "-",
        0xBE => ".",
        0xBF => "/",
        0xC0 => "`",
        0xDB => "[",
        0xDC => "\\",
        0xDD => "]",
        0xDE => "'",
        _ => $"Key 0x{virtualKey:X2}",
    };
}
