using System.Diagnostics;
using System.Text;
using Cluenaut.Capture.Interop;

namespace Cluenaut.Capture.Programs;

/// <summary>What a capture records about the program shown in it.</summary>
/// <param name="ExecutableTitle">
/// The product name in the executable's version information, or else its file name without the
/// extension, or else the window title; at most <see cref="MaxTitleLength"/> characters.
/// </param>
/// <param name="Executable">The executable's file name, when known.</param>
/// <param name="SteamTitle">The title in the Steam library, when the program is a Steam game; at most <see cref="MaxTitleLength"/> characters.</param>
public sealed record ProgramDetails(string ExecutableTitle, string? Executable, string? SteamTitle = null)
{
    /// <summary>In characters as the server counts them: Unicode code points.</summary>
    public const int MaxTitleLength = 100;

    // For a window that tells nothing about itself, because the server requires a title.
    private const string UnknownTitle = "Unknown program";

    private const uint QueryLimitedInformation = 0x1000;

    /// <summary>
    /// Asks Windows about the program that owns a window. Nothing is read from the program's memory.
    /// </summary>
    public static ProgramDetails ForWindow(nint window) =>
        Describe(ReadPath(window), ReadProductName, ReadWindowTitle(window), SteamLibrary.FindOnDisk);

    /// <summary>Chooses what to record from what could be read.</summary>
    /// <param name="path">The path of the executable, if it could be read.</param>
    /// <param name="readProductName">Reads the product name from an executable's version information.</param>
    /// <param name="windowTitle">The title of the window.</param>
    /// <param name="findSteamTitle">Finds the Steam title of an executable, or null if it has none.</param>
    public static ProgramDetails Describe(
        string? path,
        Func<string, string?> readProductName,
        string windowTitle,
        Func<string, string?>? findSteamTitle = null)
    {
        var executable = Path.GetFileName(path);

        if (string.IsNullOrEmpty(executable))
        {
            return new ProgramDetails(Shorten(windowTitle), null);
        }

        var productName = readProductName(path!);
        var title = string.IsNullOrWhiteSpace(productName)
            ? Path.GetFileNameWithoutExtension(executable)
            : productName;

        var steamTitle = findSteamTitle?.Invoke(path!) is { } found ? ShortenOrNull(found) : null;

        return new ProgramDetails(Shorten(title), executable, steamTitle);
    }

    private static string? ShortenOrNull(string title) => Shorten(title) is var shortened && title.Trim().Length > 0 ? shortened : null;

    private static string Shorten(string title)
    {
        var shortened = new StringBuilder();

        // By code point, so that no character is cut in half.
        foreach (var rune in title.Trim().EnumerateRunes().Take(MaxTitleLength))
        {
            shortened.Append(rune.ToString());
        }

        var result = shortened.ToString().TrimEnd();

        return result.Length > 0 ? result : UnknownTitle;
    }

    private static unsafe string? ReadPath(nint window)
    {
        if (NativeMethods.GetWindowThreadProcessId(window, out var processId) == 0)
        {
            return null;
        }

        // The least access that gives the path. Some programs refuse even that.
        using var process = NativeMethods.OpenProcess(QueryLimitedInformation, false, processId);

        if (process.IsInvalid)
        {
            return null;
        }

        // The longest path Windows allows.
        var buffer = new char[short.MaxValue];
        var length = (uint)buffer.Length;

        fixed (char* path = buffer)
        {
            return NativeMethods.QueryFullProcessImageName(process, 0, path, ref length)
                ? new string(path, 0, (int)length)
                : null;
        }
    }

    private static string? ReadProductName(string path)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(path).ProductName;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static unsafe string ReadWindowTitle(nint window)
    {
        const int maxLength = 512;
        var text = stackalloc char[maxLength];
        var length = NativeMethods.GetWindowText(window, text, maxLength);

        return new string(text, 0, length);
    }
}
