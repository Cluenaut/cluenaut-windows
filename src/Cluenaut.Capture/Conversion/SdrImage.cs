namespace Cluenaut.Capture.Conversion;

/// <summary>
/// An opaque 8-bit sRGB image, in blue, green, red, alpha order, row after row without padding.
/// </summary>
public sealed record SdrImage(int Width, int Height, byte[] Pixels);
