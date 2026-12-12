using Cluenaut.Capture.Input;
using Cluenaut.Shared;

namespace Cluenaut.Tray;

/// <summary>The key or combination that takes a capture, which the user chooses.</summary>
internal sealed class CaptureHotkey : IDisposable
{
    private readonly HotkeyThread _thread;
    private HotkeyChord? _chord;
    private bool _paused;

    /// <param name="chord">The chosen hotkey, or null before the user has chosen one.</param>
    /// <exception cref="System.ComponentModel.Win32Exception">The input could not be listened to.</exception>
    public CaptureHotkey(HotkeyChord? chord)
    {
        _chord = chord;
        _thread = new HotkeyThread(chord);
        _thread.Pressed += () => Pressed?.Invoke();
    }

    /// <summary>Raised on the hotkey thread: hand the work to another thread, and return at once.</summary>
    public event Action? Pressed;

    /// <summary>The hotkey, or null before one is chosen. A change takes effect at once.</summary>
    public HotkeyChord? Chord
    {
        get => _chord;
        set
        {
            _chord = value;
            Apply();
        }
    }

    /// <summary>
    /// While true, no press counts: the user is choosing a new key, and pressing it must not take a capture.
    /// </summary>
    public bool Paused
    {
        get => _paused;
        set
        {
            _paused = value;
            Apply();
        }
    }

    public void Dispose() => _thread.Dispose();

    private void Apply() => _thread.Chord = _paused ? null : _chord;
}
