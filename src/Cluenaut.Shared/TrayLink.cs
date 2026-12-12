using System.Text.Json;

namespace Cluenaut.Shared;

/// <summary>Where the account stands, for the window to show and to offer the right button.</summary>
public enum SignInState
{
    SignedOut,
    /// <summary>The browser is awaited: the window offers to cancel.</summary>
    SigningIn,
    SignedIn,
    SigningOut,
}

/// <summary>
/// What the tray process tells the window process, in sentences ready to show: the window holds no logic
/// about accounts, uploads or the server.
/// </summary>
public sealed record TrayStatus
{
    public SignInState SignIn { get; init; }
    public string Account { get; init; } = "";
    public string Connection { get; init; } = "";

    /// <summary>A problem with the connection that the user must see, or empty. Shown in a warning colour.</summary>
    public string ConnectionWarning { get; init; } = "";
    public string Version { get; init; } = "";
    public IReadOnlyList<string> Options { get; init; } = [];
    public IReadOnlyList<string> Uploads { get; init; } = [];

    /// <summary>What the upload queue is doing, in a sentence.</summary>
    public string Queue { get; init; } = "";

    /// <summary>The steps of setting up that remain, such as connecting and choosing the key. Empty once done.</summary>
    public IReadOnlyList<string> Setup { get; init; } = [];

    /// <summary>The account's quota as the server last reported it.</summary>
    public IReadOnlyList<string> Quota { get; init; } = [];

    /// <summary>The captures folder, how full it is, and the captures that wait for other accounts.</summary>
    public IReadOnlyList<string> Captures { get; init; } = [];

    /// <summary>The key that takes a capture, or null before one is chosen.</summary>
    public HotkeyChord? Hotkey { get; init; }

    public bool StartWithWindows { get; init; }

    /// <summary>Whether Update now is on offer: a newer version exists, and this copy came from the installer.</summary>
    public bool CanUpdate { get; init; }

    /// <summary>The height captures are scaled down to, or null for Original.</summary>
    public int? MaxHeight { get; init; }

    /// <summary>The captures folder, as an absolute path.</summary>
    public string CapturesFolder { get; init; } = "";

    /// <summary>The limits of the captures folder, which the user can lower: the number of captures and the megabytes.</summary>
    public int MaxCaptures { get; init; } = CaptureLimits.MaxCaptures;

    public int MaxMegabytes { get; init; } = CaptureLimits.MaxMegabytes;

    /// <summary>Whether the key only takes captures while Steam, Epic or GOG runs.</summary>
    public bool OnlyWithLauncher { get; init; }

    /// <summary>The latest message for the user, such as the outcome of a sign-in, or empty.</summary>
    public string Notice { get; init; } = "";

    /// <summary>What the app told the user lately, newest first, each with its time.</summary>
    public IReadOnlyList<string> Activity { get; init; } = [];
}

/// <summary>What the window process asks of the tray process.</summary>
public enum CommandKind
{
    SignIn,
    CancelSignIn,
    SignOut,
    /// <summary>Uses <see cref="WindowCommand.Hotkey"/>.</summary>
    SetHotkey,
    /// <summary>Uses <see cref="WindowCommand.Flag"/>.</summary>
    SetStartWithWindows,

    /// <summary>Uses <see cref="WindowCommand.Flag"/>.</summary>
    SetOnlyWithLauncher,
    /// <summary>
    /// The window is recording a new key: while <see cref="WindowCommand.Flag"/> is true, no press takes a capture.
    /// </summary>
    SetRecording,

    /// <summary>Quits the whole app, as the tray menu does: the tray asks first if captures would be lost.</summary>
    Quit,

    /// <summary>Uses <see cref="WindowCommand.Number"/>: a height from <see cref="CaptureHeight.Choices"/>, or null for Original.</summary>
    SetMaxHeight,

    /// <summary>Uses <see cref="WindowCommand.Text"/>: an absolute path. The tray checks it, and offers to move the captures.</summary>
    SetCapturesFolder,

    /// <summary>Uses <see cref="WindowCommand.Number"/>, the number of captures, and <see cref="WindowCommand.Number2"/>, the megabytes.</summary>
    SetCaptureLimits,

    /// <summary>Downloads the newer version and runs its installer. The tray decides whether it can.</summary>
    UpdateNow,
}

/// <param name="Number">The value of <see cref="CommandKind.SetMaxHeight"/>: a height, or null for Original.</param>
public sealed record WindowCommand(
    CommandKind Kind,
    HotkeyChord? Hotkey = null,
    bool Flag = false,
    int? Number = null,
    string? Text = null,
    int? Number2 = null);

/// <summary>The lines of the link between the two processes: one JSON message per line.</summary>
public static class TrayLink
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    /// <summary>The same name for every program of one user, and a different one for each user.</summary>
    public static string PipeName => "Cluenaut.Tray." + Environment.UserName;

    public static string Encode(TrayStatus status) => JsonSerializer.Serialize(status, Options);

    public static string Encode(WindowCommand command) => JsonSerializer.Serialize(command, Options);

    /// <returns>Null when the line is not a status: a damaged line is skipped, never fatal.</returns>
    public static TrayStatus? DecodeStatus(string line) => Decode<TrayStatus>(line);

    /// <returns>Null when the line is not a known command.</returns>
    public static WindowCommand? DecodeCommand(string line)
    {
        var command = Decode<WindowCommand>(line);

        return command is not null && Enum.IsDefined(command.Kind) ? command : null;
    }

    private static T? Decode<T>(string line) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize<T>(line, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
