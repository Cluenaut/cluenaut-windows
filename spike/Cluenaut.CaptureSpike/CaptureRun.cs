using System.Diagnostics;
using System.Text.Json;
using Cluenaut.Capture;
using Cluenaut.Capture.Compression;
using Cluenaut.Capture.Conversion;
using SkiaSharp;

namespace Cluenaut.CaptureSpike;

/// <summary>Captures one window, and saves the images and a report of how it went.</summary>
internal static class CaptureRun
{
    private static readonly JsonSerializerOptions ReportFormat = new() { WriteIndented = true };

    public static async Task ExecuteAsync(nint window, string directory)
    {
        var capturedAt = DateTimeOffset.Now;
        var title = ReadTitle(window);
        var stopwatch = Stopwatch.StartNew();

        var frame = await WindowCapturer.CaptureAsync(window);
        var captureTime = stopwatch.Elapsed;

        stopwatch.Restart();
        var image = SdrConverter.Convert(frame);
        var conversionTime = stopwatch.Elapsed;

        stopwatch.Restart();
        var compressed = WebpCompressor.Compress(image, new UploadOptions());
        var encodingTime = stopwatch.Elapsed;

        var fixedQuality = MeasureFixedQuality(image);

        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, capturedAt.ToString("yyyyMMdd-HHmmss-fff"));

        await File.WriteAllBytesAsync($"{path}.webp", compressed.Data);

        // The image before compression, to judge what compression lost.
        SavePng(image, $"{path}.source.png");

        // The pixels before conversion, to adjust the conversion without going back into the game.
        if (frame.Format == FramePixelFormat.RgbaFloat16)
        {
            await File.WriteAllBytesAsync($"{path}.rgba16f", frame.Pixels);
        }

        var report = new
        {
            CapturedAt = capturedAt,
            WindowTitle = title,
            Monitor = new
            {
                frame.Display.DeviceName,
                Hdr = frame.Display.IsHdr,
                frame.Display.ColorSpace,
                frame.Display.BitsPerColor,
                ReportedPeakNits = frame.Display.MaxLuminance,
            },
            Source = new { frame.Width, frame.Height },
            Result = new
            {
                FileSize = compressed.Data.Length,
                compressed.Quality,
                compressed.Width,
                compressed.Height,
                compressed.Attempts,
            },
            FixedQuality75 = fixedQuality,
            Milliseconds = new
            {
                Capture = Math.Round(captureTime.TotalMilliseconds),
                Conversion = Math.Round(conversionTime.TotalMilliseconds),
                Encoding = Math.Round(encodingTime.TotalMilliseconds),
            },
        };

        await File.WriteAllTextAsync($"{path}.json", JsonSerializer.Serialize(report, ReportFormat));

        Console.WriteLine($"""
            {capturedAt:HH:mm:ss} "{title}"
              {(frame.Display.IsHdr ? "HDR" : "SDR")} monitor, window {frame.Width} × {frame.Height}
              {compressed.Width} × {compressed.Height}, {compressed.Data.Length:N0} bytes, quality {compressed.Quality}
              capture {captureTime.TotalMilliseconds:N0} ms, conversion {conversionTime.TotalMilliseconds:N0} ms, encoding {encodingTime.TotalMilliseconds:N0} ms ({compressed.Attempts} attempts)
              {path}.webp
            """);

        foreach (var row in fixedQuality)
        {
            Console.WriteLine($"  quality 75 at {row.Width} × {row.Height}: {row.FileSize:N0} bytes, resize {row.ResizeMilliseconds} ms, encoding {row.EncodingMilliseconds} ms");
        }
    }

    private sealed record FixedQualityResult(int Height, int Width, int FileSize, long ResizeMilliseconds, long EncodingMilliseconds);

    /// <summary>
    /// Encodes the image at the app's fixed quality 75, at its own height and scaled to 1440 and 1080,
    /// as the maximum height setting would. The sizes are for judging the server's limits, and are not saved.
    /// </summary>
    private static unsafe List<FixedQualityResult> MeasureFixedQuality(SdrImage image)
    {
        var results = new List<FixedQualityResult>();

        fixed (byte* pixels = image.Pixels)
        {
            var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using var source = new SKPixmap(info, (nint)pixels, info.RowBytes);

            foreach (var maxHeight in new[] { int.MaxValue, 1440, 1080 })
            {
                if (maxHeight != int.MaxValue && maxHeight >= image.Height)
                {
                    continue;
                }

                var (width, height) = maxHeight >= image.Height
                    ? (image.Width, image.Height)
                    : ImageSizing.Scale(image.Width, image.Height, (double)maxHeight / image.Height);

                var stopwatch = Stopwatch.StartNew();
                using var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque));
                using var target = bitmap.PeekPixels();

                if (width == image.Width)
                {
                    source.ReadPixels(target);
                }
                else
                {
                    source.ScalePixels(target, new SKSamplingOptions(SKCubicResampler.Mitchell));
                }

                var resize = stopwatch.ElapsedMilliseconds;

                stopwatch.Restart();
                using var data = target.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossy, 75))
                    ?? throw new InvalidOperationException("The image could not be encoded.");
                results.Add(new FixedQualityResult(height, width, (int)data.Size, resize, stopwatch.ElapsedMilliseconds));
            }
        }

        return results;
    }

    private static unsafe string ReadTitle(nint window)
    {
        const int maxLength = 512;
        var text = stackalloc char[maxLength];
        var length = Win32.GetWindowText(window, text, maxLength);

        return new string(text, 0, length);
    }

    private static void SavePng(SdrImage image, string path)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Opaque);

        using var copy = SKImage.FromPixelCopy(info, image.Pixels, info.RowBytes);
        using var data = copy.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }
}
