using System.ComponentModel;
using System.Runtime.InteropServices;
using Cluenaut.Capture.Input;
using Cluenaut.Shared;

namespace Cluenaut.Tray;

/// <summary>
/// Watches the hotkey on a thread of its own, with a message-only window and its own message loop, so
/// that it depends on no UI framework and a busy window cannot make it miss a key.
/// </summary>
internal sealed partial class HotkeyThread : IDisposable
{
    private const uint QuitMessage = 0x0012;

    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new();
    private RawKeyListener? _listener;
    private uint _threadId;
    private Exception? _failure;

    /// <exception cref="Win32Exception">The input could not be listened to.</exception>
    public HotkeyThread(HotkeyChord? chord)
    {
        _thread = new Thread(() => Run(chord)) { IsBackground = true, Name = "Hotkey" };
        _thread.Start();
        _ready.Wait();

        if (_failure is Win32Exception failure)
        {
            throw failure;
        }
    }

    /// <summary>Raised on the hotkey thread: hand the work to another thread, and return at once.</summary>
    public event Action? Pressed;

    /// <summary>The chord that counts as a press, or null for none. It can change while listening.</summary>
    public HotkeyChord? Chord
    {
        get => _listener?.Chord;
        set
        {
            if (_listener is not null)
            {
                _listener.Chord = value;
            }
        }
    }

    public void Dispose()
    {
        if (_threadId != 0)
        {
            PostThreadMessage(_threadId, QuitMessage, 0, 0);
            _thread.Join(TimeSpan.FromSeconds(1));
        }

        _ready.Dispose();
    }

    private void Run(HotkeyChord? chord)
    {
        try
        {
            const nint messageOnlyParent = -3;
            var window = CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, messageOnlyParent, 0, 0, 0);

            if (window == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            _threadId = GetCurrentThreadId();
            _listener = new RawKeyListener(window, chord);
            _ready.Set();

            while (GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (message.Id == RawKeyListener.InputMessage && _listener.IsPress(message.LParam))
                {
                    Pressed?.Invoke();
                }

                // Lets Windows release the input.
                DefWindowProc(message.Window, message.Id, message.WParam, message.LParam);
            }
        }
        catch (Win32Exception e)
        {
            _failure = e;
            _ready.Set();
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(
        uint extendedStyle,
        string className,
        string? title,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW", SetLastError = true)]
    private static partial int GetMessage(out Message message, nint window, uint first, uint last);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial nint DefWindowProc(nint window, uint message, nuint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "PostThreadMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessage(uint thread, uint message, nuint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }
}
