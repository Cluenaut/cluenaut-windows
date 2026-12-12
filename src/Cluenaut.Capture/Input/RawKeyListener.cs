using Cluenaut.Shared;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Cluenaut.Capture.Input;

/// <summary>
/// Watches for a key or a combination with Raw Input. Windows then sends the window every key press:
/// all but the chosen chord are ignored, and none is kept or logged. Unlike a registered hotkey, the key
/// still reaches the game and other programs, and F12 can be used.
/// </summary>
public sealed partial class RawKeyListener
{
    /// <summary>The message that brings the input to the window, <c>WM_INPUT</c>.</summary>
    public const int InputMessage = 0x00FF;

    private const ushort GenericDesktopPage = 0x01;
    private const ushort KeyboardUsage = 0x06;
    private const uint ReceiveInBackground = 0x100;
    private const uint GetInput = 0x10000003;
    private const uint KeyboardType = 1;
    private const ushort KeyReleased = 0x01;

    private readonly HotkeyMatcher _matcher = new();
    private volatile HotkeyChord? _chord;

    /// <summary>
    /// Starts listening. The input arrives as <see cref="InputMessage"/> messages to
    /// <paramref name="window"/>, which may be a message-only window.
    /// </summary>
    public unsafe RawKeyListener(nint window, HotkeyChord? chord = null)
    {
        _chord = chord;

        var device = new Device
        {
            UsagePage = GenericDesktopPage,
            Usage = KeyboardUsage,
            Flags = ReceiveInBackground,
            Target = window,
        };

        if (!RegisterRawInputDevices(&device, 1, (uint)sizeof(Device)))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    /// <summary>The chord that counts as a press, or null for none. It can change while listening.</summary>
    public HotkeyChord? Chord
    {
        get => _chord;
        set => _chord = value;
    }

    /// <summary>
    /// Whether an input message, given its <c>lParam</c>, is the chord's key going down with its modifier keys
    /// held. Holding the key counts once.
    /// </summary>
    public unsafe bool IsPress(nint input)
    {
        Input data;
        var size = (uint)sizeof(Input);
        var read = GetRawInputData(input, GetInput, &data, &size, (uint)sizeof(Header));

        if (read == uint.MaxValue || data.Header.Type != KeyboardType)
        {
            return false;
        }

        return _matcher.IsPress(
            _chord,
            data.Keyboard.VirtualKey,
            (data.Keyboard.Flags & KeyReleased) == 0,
            HeldModifiers);
    }

    private static KeyModifiers HeldModifiers()
    {
        var modifiers = KeyModifiers.None;

        if (IsDown(0x12))
        {
            modifiers |= KeyModifiers.Alt;
        }

        if (IsDown(0x11))
        {
            modifiers |= KeyModifiers.Control;
        }

        if (IsDown(0x10))
        {
            modifiers |= KeyModifiers.Shift;
        }

        if (IsDown(0x5B) || IsDown(0x5C))
        {
            modifiers |= KeyModifiers.Windows;
        }

        return modifiers;
    }

    private static bool IsDown(int virtualKey) => GetAsyncKeyState(virtualKey) < 0;

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int virtualKey);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool RegisterRawInputDevices(Device* devices, uint count, uint size);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static unsafe partial uint GetRawInputData(
        nint input,
        uint command,
        Input* data,
        uint* size,
        uint headerSize);

    // RAWINPUTDEVICE
    [StructLayout(LayoutKind.Sequential)]
    private struct Device
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public nint Target;
    }

    // RAWINPUTHEADER
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public uint Type;
        public uint Size;
        public nint Device;
        public nint WParam;
    }

    // RAWKEYBOARD
    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard
    {
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VirtualKey;
        public uint Message;
        public uint ExtraInformation;
    }

    // RAWINPUT, as filled for a keyboard
    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public Header Header;
        public Keyboard Keyboard;
    }
}
