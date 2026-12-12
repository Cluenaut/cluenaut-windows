namespace Cluenaut.Tray.Update;

/// <summary>
/// The rules of Update now: whether a copy can update itself, where the release keeps the files, and how the
/// installer is started. Nothing here touches the network or starts a process, so the tests cover it.
/// </summary>
internal static class AppUpdate
{
    /// <summary>Where the releases are, and so the installers: the same repository as this source.</summary>
    public const string Releases = "https://github.com/Cluenaut/cluenaut-windows/releases/download";

    /// <summary>Written beside the program by the installer, and by nothing else: it marks an installed copy.</summary>
    public const string UninstallerName = "unins000.exe";

    /// <summary>
    /// The version to update to: the server's latest, if it is newer than this one and the release can be named
    /// from it (<c>1.2.0</c>, not <c>1.2</c> or <c>1.2.0.4</c>). Null otherwise.
    /// </summary>
    public static Version? Offer(string? latest, Version current) =>
        UpdateNotice.Newer(latest, current) is { Build: >= 0, Revision: <= 0 } newer ? newer : null;

    /// <summary>The installer's file name in the release, such as <c>Cluenaut-1.2.0-win-x64-setup.exe</c>.</summary>
    public static string SetupName(Version version) => $"Cluenaut-{version.ToString(3)}-win-x64-setup.exe";

    /// <summary>The address of a file of the release <c>v1.2.0</c>.</summary>
    public static Uri ReleaseFile(Version version, string name) =>
        new($"{Releases}/v{version.ToString(3)}/{name}");

    /// <summary>
    /// Whether the program in this folder can be replaced by the installer: it was installed by it, and the user can
    /// write to the folder, so that the update asks for no rights. A copy from the zip is neither.
    /// </summary>
    public static bool IsUpdatableCopy(string folder) =>
        File.Exists(Path.Combine(folder, UninstallerName)) && IsWritable(folder);

    /// <summary>
    /// The arguments that make the installer run without a window, over the folder the program runs from (the
    /// installer's own record may name another, older copy). Null if the folder cannot be passed safely.
    /// </summary>
    public static string? InstallerArguments(string folder)
    {
        var path = folder.TrimEnd('\\', '/');

        return path.Length > 2
            && Path.IsPathRooted(path)
            && !path.Contains('"')
            && !path.Contains('\r')
            && !path.Contains('\n')
            ? $"/SILENT /SUPPRESSMSGBOXES /NORESTART /DIR=\"{path}\""
            : null;
    }

    private static bool IsWritable(string folder)
    {
        try
        {
            var probe = Path.Combine(folder, $".write-test-{Guid.NewGuid():N}");

            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
