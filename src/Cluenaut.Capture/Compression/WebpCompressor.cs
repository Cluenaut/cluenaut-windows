using Cluenaut.Capture.Conversion;
using SkiaSharp;

namespace Cluenaut.Capture.Compression;

/// <param name="Attempts">How many times the image was encoded to find this result.</param>
public sealed record CompressedImage(byte[] Data, int Quality, int Width, int Height, int Attempts);

/// <summary>
/// Compresses an image to lossy WebP at a constant quality. The size is what gives way: the image is scaled
/// down to the user's maximum height and the server's maximum pixels, and if the file still exceeds the
/// maximum file size, by 10% at a time until it fits.
/// </summary>
public static class WebpCompressor
{
    /// <summary>The WebP quality of every capture.</summary>
    public const int Quality = 75;

    private const double ShrinkFactor = 0.9;

    /// <param name="maxHeight">The height to scale down to, or null to leave the height alone.</param>
    /// <exception cref="CaptureException">The image cannot be encoded, or fits the file size at no size.</exception>
    public static unsafe CompressedImage Compress(SdrImage image, UploadOptions options, int? maxHeight = null)
    {
        if (image.Pixels.Length != (long)image.Width * image.Height * 4)
        {
            throw new ArgumentException("The pixels don't match the size of the image.", nameof(image));
        }

        var (limitedWidth, limitedHeight) = ImageSizing.Limit(image.Width, image.Height, maxHeight, options.MaxPixels);

        fixed (byte* pixels = image.Pixels)
        {
            var info = Describe(image.Width, image.Height);
            using var source = new SKPixmap(info, (nint)pixels, info.RowBytes);
            var (width, height) = (limitedWidth, limitedHeight);
            var factor = 1.0;
            var attempts = 0;

            while (true)
            {
                using var scaled = Resize(source, width, height);
                var data = Encode(scaled.Pixels, ref attempts);

                if (data.Length <= options.MaxFileSize)
                {
                    return new CompressedImage(data, Quality, width, height, attempts);
                }

                if (width == 1 && height == 1)
                {
                    throw new CaptureException("The image cannot be compressed to the maximum file size.");
                }

                // Always scaled from the original, so that the losses don't add up.
                factor *= ShrinkFactor;
                (width, height) = ImageSizing.Scale(limitedWidth, limitedHeight, factor);
            }
        }
    }

    private static SKImageInfo Describe(int width, int height) =>
        new(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);

    private static ResizedImage Resize(SKPixmap source, int width, int height)
    {
        if (width == source.Width && height == source.Height)
        {
            return new ResizedImage(null, source);
        }

        var bitmap = new SKBitmap(Describe(width, height));
        var pixels = bitmap.PeekPixels();

        if (!source.ScalePixels(pixels, new SKSamplingOptions(SKCubicResampler.Mitchell)))
        {
            pixels.Dispose();
            bitmap.Dispose();

            throw new CaptureException("The image could not be resized.");
        }

        return new ResizedImage(bitmap, pixels);
    }

    private static byte[] Encode(SKPixmap pixels, ref int attempts)
    {
        attempts++;

        using var data = pixels.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, Quality))
            ?? throw new CaptureException("The image could not be encoded.");

        return data.ToArray();
    }

    /// <summary>Pixels at the wanted size: a resized copy, or the original when it already fits.</summary>
    private sealed class ResizedImage(SKBitmap? copy, SKPixmap pixels) : IDisposable
    {
        public SKPixmap Pixels { get; } = pixels;

        public void Dispose()
        {
            // The original belongs to the caller.
            if (copy is not null)
            {
                Pixels.Dispose();
                copy.Dispose();
            }
        }
    }
}
