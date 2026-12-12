namespace Cluenaut.Tray;

/// <summary>
/// Whether the server's latest version is newer than this one, and whether the user has been told. The app
/// asks the server again and again, so each newer version is announced once while the app runs.
/// </summary>
/// <param name="current">The version of this program.</param>
internal sealed class UpdateNotice(Version current)
{
    private Version? _announced;

    /// <summary>The newer version that exists, or null if there is none or the server's is not a version.</summary>
    public static Version? Newer(string? latest, Version current) =>
        Version.TryParse(latest, out var newest) && newest > current ? newest : null;

    /// <summary>What to tell the user now, or null if there is nothing new to say.</summary>
    public string? Announce(string? latest)
    {
        if (Newer(latest, current) is not { } newer || newer == _announced)
        {
            return null;
        }

        _announced = newer;

        return $"Version {newer} is available. Download it from the tray menu.";
    }
}
