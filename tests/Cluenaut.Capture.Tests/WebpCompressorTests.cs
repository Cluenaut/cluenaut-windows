using Cluenaut.Capture.Compression;
using Cluenaut.Capture.Conversion;

namespace Cluenaut.Capture.Tests;

public sealed class WebpCompressorTests
{
    private static readonly UploadOptions Defaults = new();

    [Fact]
    public void KeepsTheSizeOfAnImageThatFits()
    {
        var actual = WebpCompressor.Compress(Flat(640, 360), Defaults);

        Assert.Equal((640, 360, 1), (actual.Width, actual.Height, actual.Attempts));
    }

    [Fact]
    public void AlwaysEncodesAtQuality75()
    {
        Assert.Equal(75, WebpCompressor.Quality);
        Assert.Equal(75, WebpCompressor.Compress(Noise(200, 200), Defaults).Quality);
    }

    [Fact]
    public void ScalesAnImageOverTheMaximumPixels()
    {
        var actual = WebpCompressor.Compress(Flat(800, 400), Defaults with { MaxPixels = 400 * 200 });

        Assert.Equal((400, 200), (actual.Width, actual.Height));
    }

    [Fact]
    public void ScalesAnImageTallerThanTheMaximumHeight()
    {
        var actual = WebpCompressor.Compress(Flat(800, 400), Defaults, maxHeight: 200);

        Assert.Equal((400, 200), (actual.Width, actual.Height));
    }

    [Fact]
    public void NeverScalesUpToTheMaximumHeight()
    {
        var actual = WebpCompressor.Compress(Flat(800, 400), Defaults, maxHeight: 1080);

        Assert.Equal((800, 400), (actual.Width, actual.Height));
    }

    [Fact]
    public void AppliesTheMaximumPixelsAfterTheMaximumHeight()
    {
        var actual = WebpCompressor.Compress(Flat(800, 400), Defaults with { MaxPixels = 100 * 50 }, maxHeight: 200);

        Assert.InRange(actual.Width * actual.Height, 1, 100 * 50);
        Assert.Equal(2, (double)actual.Width / actual.Height, precision: 1);
    }

    [Fact]
    public void ShrinksAnImageByTenPercentAtATimeUntilTheFileFits()
    {
        var image = Noise(400, 400);
        var full = WebpCompressor.Compress(image, Defaults);
        var maximum = full.Data.Length / 2;

        var actual = WebpCompressor.Compress(image, Defaults with { MaxFileSize = maximum });

        Assert.InRange(actual.Data.Length, 1, maximum);
        Assert.True(actual.Attempts > 1);
        Assert.Equal(75, actual.Quality);
        Assert.Equal(actual.Width, actual.Height);

        // Sizes are 360, 324, 291, ... : the image only ever shrinks in steps of 10% of the first size.
        var steps = Enumerable.Range(1, actual.Attempts - 1).Select(n => (int)(400 * Math.Pow(0.9, n) + 1e-6));
        Assert.Equal(steps.Last(), actual.Width);
    }

    [Fact]
    public void ShrinksFromTheSizeAfterTheLimitsNotFromTheOriginal()
    {
        var image = Noise(400, 400);
        var limited = Defaults with { MaxPixels = 200 * 200 };
        var maximum = WebpCompressor.Compress(image, limited).Data.Length - 1;

        var actual = WebpCompressor.Compress(image, limited with { MaxFileSize = maximum });

        Assert.Equal(180, actual.Width);
    }

    [Fact]
    public void FailsWhenNoSizeFits()
    {
        Assert.Throws<CaptureException>(
            () => WebpCompressor.Compress(Noise(100, 100), Defaults with { MaxFileSize = 10 }));
    }

    private static SdrImage Flat(int width, int height) => new(width, height, new byte[width * height * 4]);

    /// <summary>Random pixels, which compress badly. The same for every run.</summary>
    private static SdrImage Noise(int width, int height)
    {
        var pixels = new byte[width * height * 4];
        new Random(1).NextBytes(pixels);

        return new SdrImage(width, height, pixels);
    }
}
