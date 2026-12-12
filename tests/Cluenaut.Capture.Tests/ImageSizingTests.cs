using Cluenaut.Capture.Compression;

namespace Cluenaut.Capture.Tests;

public sealed class ImageSizingTests
{
    private const int FourK = 3840 * 2160;

    [Theory]
    [InlineData(1, 1)]
    [InlineData(640, 360)]
    [InlineData(3840, 2160)]
    [InlineData(2160, 3840)]
    public void KeepsAnImageWithinTheMaximumPixels(int width, int height)
    {
        Assert.Equal((width, height), ImageSizing.Fit(width, height, FourK));
    }

    [Theory]
    [InlineData(5120, 2880, 3840, 2160)]
    [InlineData(7680, 4320, 3840, 2160)]
    [InlineData(2880, 5120, 2160, 3840)]
    public void ScalesALargerImageKeepingItsAspectRatio(int width, int height, int newWidth, int newHeight)
    {
        Assert.Equal((newWidth, newHeight), ImageSizing.Fit(width, height, FourK));
    }

    [Theory]
    [InlineData(3841, 2160)]
    [InlineData(3840, 2161)]
    [InlineData(5120, 1440)]
    [InlineData(7001, 3999)]
    public void NeverExceedsTheMaximumPixels(int width, int height)
    {
        var (newWidth, newHeight) = ImageSizing.Fit(width, height, FourK);

        Assert.InRange((long)newWidth * newHeight, 1, FourK);
        // Within one pixel of the exact ratio on each side.
        Assert.InRange(newHeight - (double)newWidth * height / width, -1.5, 1.5);
    }

    [Theory]
    [InlineData(3840, 2160, null, 11_059_200, 3840, 2160)]
    [InlineData(3840, 2160, 2160, 11_059_200, 3840, 2160)]
    [InlineData(3840, 2160, 1440, 11_059_200, 2560, 1440)]
    [InlineData(3840, 2160, 1080, 11_059_200, 1920, 1080)]
    [InlineData(3840, 2160, 720, 11_059_200, 1280, 720)]
    [InlineData(1280, 720, 1080, 11_059_200, 1280, 720)]
    [InlineData(5120, 1440, 1080, 11_059_200, 3840, 1080)]
    public void ScalesDownToTheMaximumHeightAndNeverUp(int width, int height, int? maxHeight, int maxPixels, int newWidth, int newHeight)
    {
        Assert.Equal((newWidth, newHeight), ImageSizing.Limit(width, height, maxHeight, maxPixels));
    }

    [Fact]
    public void LimitsThePixelsOfWhatTheHeightLeaves()
    {
        var (width, height) = ImageSizing.Limit(5120, 2880, 2160, 5_000_000);

        Assert.InRange((long)width * height, 1, 5_000_000);
        Assert.InRange(width / (double)height, 5120 / 2880.0 - 0.01, 5120 / 2880.0 + 0.01);
    }

    [Fact]
    public void KeepsAtLeastOnePixelOnEachSide()
    {
        Assert.Equal((10, 1), ImageSizing.Scale(1000, 1, 0.01));
        Assert.Equal((1, 10), ImageSizing.Scale(1, 1000, 0.01));
    }
}
