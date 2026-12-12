namespace Cluenaut.CaptureSpike;

/// <summary>A key combination as RegisterHotKey takes it.</summary>
internal sealed record Hotkey(uint Modifiers, uint VirtualKey)
{
    private const uint Alt = 0x1;
    private const uint Control = 0x2;
    private const uint Shift = 0x4;
    private const uint Windows = 0x8;
    private const uint F1 = 0x70;
    private const uint F12 = 0x7B;
    private const uint PrintScreen = 0x2C;

    /// <summary>
    /// Windows reserves F12 alone for debuggers, so RegisterHotKey refuses it.
    /// </summary>
    public bool NeedsRawInput => Modifiers == 0 && VirtualKey == F12;

    /// <summary>
    /// Reads a combination such as <c>Ctrl+Alt+S</c>: any modifiers, then a letter, a digit,
    /// PrintScreen or a function key.
    /// </summary>
    public static Hotkey? Parse(string text)
    {
        var parts = text.ToUpperInvariant().Split('+', StringSplitOptions.TrimEntries);
        uint modifiers = 0;

        foreach (var part in parts[..^1])
        {
            var modifier = part switch
            {
                "ALT" => Alt,
                "CTRL" => Control,
                "SHIFT" => Shift,
                "WIN" => Windows,
                _ => 0u,
            };

            if (modifier == 0)
            {
                return null;
            }

            modifiers |= modifier;
        }

        var key = ParseKey(parts[^1]);

        return key is null ? null : new Hotkey(modifiers, key.Value);
    }

    private static uint? ParseKey(string name)
    {
        // The virtual key codes of letters and digits are their characters.
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
        {
            return name[0];
        }

        if (name == "PRINTSCREEN")
        {
            return PrintScreen;
        }

        if (name.StartsWith('F') && uint.TryParse(name.AsSpan(1), out var number)
            && number is >= 1 and <= 24)
        {
            return F1 + number - 1;
        }

        return null;
    }
}
