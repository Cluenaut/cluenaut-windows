using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cluenaut.Capture.Compression;
using Cluenaut.Capture.Input;
using Cluenaut.Shared;

namespace Cluenaut.Tray.SignIn;

/// <summary>
/// <c>settings.json</c>: the choices the user made on this PC, such as the capture hotkey, the maximum height
/// and the captures folder with its limits, and the account the captures belong to. The upload options belong
/// to the account and come from the server each time.
/// </summary>
internal sealed class SettingsFile(string path)
{
    private const string HotkeyEntry = "hotkey";
    private const string OnlyWithLauncherEntry = "only_with_launcher";
    private const string AccountEntry = "account";
    private const string MaxHeightEntry = "max_height";
    private const string CapturesFolderEntry = "captures_folder";
    private const string MaxCapturesEntry = "max_captures";
    private const string MaxMegabytesEntry = "max_megabytes";
    // Kept by earlier versions, which saved the server's options: removed at the next save.
    private const string LegacyUploadOptionsEntry = "upload_options";

    private readonly Lock _lock = new();

    public static SettingsFile Default { get; } = new(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cluenaut",
        "settings.json"));

    public string Path { get; } = path;

    /// <summary>The chosen hotkey, or null if none was chosen yet or the saved one is unusable.</summary>
    public HotkeyChord? ReadHotkey()
    {
        lock (_lock)
        {
            try
            {
                return ReadText() is { } text
                    && JsonNode.Parse(text) is JsonObject root
                    && root[HotkeyEntry] is JsonObject entry
                    && entry.Deserialize<WireHotkey>() is { } wire
                        ? wire.Validate()
                        : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    /// <exception cref="IOException">The file cannot be written.</exception>
    public void SaveHotkey(HotkeyChord chord) =>
        Save(HotkeyEntry, JsonSerializer.SerializeToNode(new WireHotkey(chord.VirtualKey, (int)chord.Modifiers)));

    /// <summary>Whether the key only takes captures while a game launcher runs. False if never chosen.</summary>
    public bool ReadOnlyWithLauncher()
    {
        lock (_lock)
        {
            return ReadRoot()[OnlyWithLauncherEntry] is JsonValue value
                && value.TryGetValue<bool>(out var enabled)
                && enabled;
        }
    }

    /// <exception cref="IOException">The file cannot be written.</exception>
    public void SaveOnlyWithLauncher(bool enabled) => Save(OnlyWithLauncherEntry, JsonValue.Create(enabled));

    /// <summary>
    /// The captures folder the user chose, or null for the default: none was chosen, or the saved value is
    /// not an absolute path.
    /// </summary>
    public string? ReadCapturesFolder()
    {
        lock (_lock)
        {
            return ReadRoot()[CapturesFolderEntry] is JsonValue value
                && value.TryGetValue<string>(out var folder)
                && System.IO.Path.IsPathFullyQualified(folder)
                    ? folder
                    : null;
        }
    }

    /// <summary>Saves the captures folder, or the default when null.</summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void SaveCapturesFolder(string? folder) => Save(CapturesFolderEntry, folder is null ? null : JsonValue.Create(folder));

    /// <summary>
    /// The limits of the captures folder: how many captures, and how many megabytes of 1,000,000 bytes. A value
    /// that is missing, below 1 or above the default is replaced by the default, which only lowering goes under.
    /// </summary>
    public (int Captures, int Megabytes) ReadCaptureLimits()
    {
        lock (_lock)
        {
            var root = ReadRoot();

            return (ReadLimit(root, MaxCapturesEntry, CaptureLimits.MaxCaptures), ReadLimit(root, MaxMegabytesEntry, CaptureLimits.MaxMegabytes));
        }
    }

    /// <exception cref="IOException">The file cannot be written.</exception>
    public void SaveCaptureLimits(int captures, int megabytes)
    {
        Save(MaxCapturesEntry, JsonValue.Create(captures));
        Save(MaxMegabytesEntry, JsonValue.Create(megabytes));
    }

    private static int ReadLimit(JsonObject root, string entry, int ceiling) =>
        root[entry] is JsonValue value && value.TryGetValue<int>(out var limit) && limit >= 1 && limit <= ceiling
            ? limit
            : ceiling;

    /// <summary>The height captures are scaled down to, or null for Original (the default) or an unusable saved value.</summary>
    public int? ReadMaxHeight()
    {
        lock (_lock)
        {
            return ReadRoot()[MaxHeightEntry] is JsonValue value
                && value.TryGetValue<int>(out var height)
                && CaptureHeight.IsChoice(height)
                    ? height
                    : null;
        }
    }

    /// <summary>Saves the maximum height, or Original when null.</summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void SaveMaxHeight(int? height) => Save(MaxHeightEntry, height is { } value ? JsonValue.Create(value) : null);

    /// <summary>
    /// The email of the account this PC is connected as, as the server last said. Kept so that a capture
    /// taken before the server answers, for example on a PC that starts offline, belongs to its account.
    /// </summary>
    public string? ReadAccount()
    {
        lock (_lock)
        {
            return ReadRoot()[AccountEntry] is JsonValue value
                && value.TryGetValue<string>(out var email)
                && email.Length > 0
                    ? email
                    : null;
        }
    }

    /// <summary>Remembers the connected account's email, or forgets it when null.</summary>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void SaveAccount(string? email) => Save(AccountEntry, email is null ? null : JsonValue.Create(email));

    private void Save(string entry, JsonNode? value)
    {
        lock (_lock)
        {
            var root = ReadRoot();
            root[entry] = value;
            root.Remove(LegacyUploadOptionsEntry);

            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);

            AtomicFile.WriteAllText(Path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
    }

    private string? ReadText()
    {
        try
        {
            return File.ReadAllText(Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Other entries stay as they are, and a damaged file is replaced.
    private JsonObject ReadRoot()
    {
        try
        {
            return ReadText() is { } text && JsonNode.Parse(text) is JsonObject root ? root : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record WireHotkey(
        [property: JsonPropertyName("key")] int? Key,
        [property: JsonPropertyName("modifiers")] int? Modifiers)
    {
        public HotkeyChord? Validate() =>
            this is { Key: > 0 and <= 254 and var key, Modifiers: >= 0 and <= 15 and var modifiers }
            && HotkeyChord.IsChoosable((ushort)key)
                ? new HotkeyChord((ushort)key, (KeyModifiers)modifiers)
                : null;
    }
}
