namespace Cluenaut.Shared;

/// <summary>
/// The most that the captures folder may hold, which the user can only lower in Settings. A megabyte
/// is 1,000,000 bytes.
/// </summary>
public static class CaptureLimits
{
    public const int MaxCaptures = 200;
    public const int MaxMegabytes = 1000;

    public const long BytesPerMegabyte = 1_000_000;
}
