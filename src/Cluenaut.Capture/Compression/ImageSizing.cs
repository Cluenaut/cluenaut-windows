namespace Cluenaut.Capture.Compression;

public static class ImageSizing
{
    /// <summary>
    /// The size of an image scaled down to hold no more than <paramref name="maxPixels"/>, keeping its
    /// aspect ratio. An image that already fits keeps its size.
    /// </summary>
    public static (int Width, int Height) Fit(int width, int height, int maxPixels)
    {
        var pixels = (long)width * height;

        return pixels <= maxPixels ? (width, height) : Scale(width, height, Math.Sqrt((double)maxPixels / pixels));
    }

    /// <summary>
    /// The size of an image scaled down to a maximum height, if one is set, and then to hold no more than
    /// <paramref name="maxPixels"/>, keeping its aspect ratio. It never scales up.
    /// </summary>
    public static (int Width, int Height) Limit(int width, int height, int? maxHeight, int maxPixels)
    {
        var factor = maxHeight is { } limit && height > limit ? (double)limit / height : 1.0;
        var pixels = (long)width * height;

        if (pixels * factor * factor > maxPixels)
        {
            factor = Math.Sqrt((double)maxPixels / pixels);
        }

        return factor == 1.0 ? (width, height) : Scale(width, height, factor);
    }

    /// <summary>The size of an image scaled by a factor, at least one pixel on each side.</summary>
    public static (int Width, int Height) Scale(int width, int height, double factor)
    {
        // The tolerance keeps an exact result, such as 0.75 × 5120, from being rounded down.
        const double tolerance = 1e-6;

        return (
            Math.Max(1, (int)(width * factor + tolerance)),
            Math.Max(1, (int)(height * factor + tolerance)));
    }
}
