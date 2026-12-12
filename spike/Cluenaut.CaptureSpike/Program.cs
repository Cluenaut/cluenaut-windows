using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Cluenaut.Capture.Input;
using Cluenaut.Shared;
using Cluenaut.CaptureSpike;

// Without this modifier, holding the keys down would repeat the capture.
const uint noRepeat = 0x4000;
const int hotkeyId = 1;

Console.OutputEncoding = Encoding.UTF8;

if (args is not ["--hotkey", var combination] || Hotkey.Parse(combination) is not { } hotkey)
{
    Console.Error.WriteLine("Usage: Cluenaut.CaptureSpike --hotkey <combination, such as Ctrl+Alt+S>");

    return 2;
}

var directory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Cluenaut",
    "spike-captures");

// The messages arrive on the thread that asks for them, so everything stays on this one.
RawKeyListener? rawKey = null;

if (hotkey.NeedsRawInput)
{
    rawKey = new RawKeyListener(Win32.CreateMessageWindow(), new HotkeyChord((ushort)hotkey.VirtualKey));
}
else if (!Win32.RegisterHotKey(0, hotkeyId, hotkey.Modifiers | noRepeat, hotkey.VirtualKey))
{
    var error = new Win32Exception(Marshal.GetLastPInvokeError());
    Console.Error.WriteLine($"{combination} cannot be registered: {error.Message}");

    return 1;
}

Console.WriteLine($"Press {combination} in a game to capture it. Press Ctrl+C here to quit.");
Console.WriteLine($"Captures are saved in {directory}");

while (Win32.GetMessage(out var message, 0, 0, 0) > 0)
{
    var pressed = message.Id == Win32.WmHotkey;

    if (message.Id == RawKeyListener.InputMessage && rawKey is not null)
    {
        pressed = rawKey.IsPress(message.LParam);

        // Lets Windows release the input.
        Win32.DefWindowProc(message.Window, message.Id, message.WParam, message.LParam);
    }

    if (!pressed)
    {
        continue;
    }

    var window = Win32.GetForegroundWindow();

    if (window == 0)
    {
        Console.Error.WriteLine("There is no foreground window.");

        continue;
    }

    try
    {
        CaptureRun.ExecuteAsync(window, directory).GetAwaiter().GetResult();
    }
    catch (Exception e)
    {
        // Report any failure and wait for the next press.
        Console.Error.WriteLine($"Capture failed: {e.Message}");
    }
}

return 0;
