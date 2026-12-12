namespace Cluenaut.Capture;

public enum FramePixelFormat
{
    /// <summary>8-bit sRGB, in blue, green, red, alpha order.</summary>
    Bgra8,

    /// <summary>16-bit float linear scRGB, in red, green, blue, alpha order; 1.0 is 80 nits.</summary>
    RgbaFloat16,
}

/// <summary>The pixels of a window as captured, row after row without padding.</summary>
public sealed record CapturedFrame(
    int Width,
    int Height,
    FramePixelFormat Format,
    byte[] Pixels,
    DisplayInfo Display);
