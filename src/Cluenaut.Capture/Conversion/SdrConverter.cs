using System.Runtime.InteropServices;

namespace Cluenaut.Capture.Conversion;

public static class SdrConverter
{
    private const float ScRgbWhiteNits = 80;

    // Every 16-bit float, as brightness relative to paper white.
    private static readonly float[] FromHalf = BuildFromHalf();

    // The 8-bit sRGB value of linear brightness from 0 to 1, in 65,536 steps.
    private static readonly byte[] ToSrgb = BuildToSrgb();

    /// <summary>
    /// The frame as an SDR image. An 8-bit frame is not copied: its own pixels become the image's, made
    /// opaque.
    /// </summary>
    public static SdrImage Convert(CapturedFrame frame)
    {
        return frame.Format switch
        {
            FramePixelFormat.Bgra8 => MakeOpaque(frame),
            FramePixelFormat.RgbaFloat16 => FromHdr(frame),
            _ => throw new ArgumentOutOfRangeException(nameof(frame), frame.Format, "Unknown pixel format."),
        };
    }

    private static SdrImage MakeOpaque(CapturedFrame frame)
    {
        // In place: a copy of a 4K frame would take another 33 MB.
        var pixels = frame.Pixels;

        for (var i = 3; i < pixels.Length; i += 4)
        {
            pixels[i] = byte.MaxValue;
        }

        return new SdrImage(frame.Width, frame.Height, pixels);
    }

    private static SdrImage FromHdr(CapturedFrame frame)
    {
        var curve = new ToneCurve(frame.Display.MaxLuminance);
        var pixels = new byte[checked(frame.Width * frame.Height * 4)];

        Parallel.For(0, frame.Height, y =>
        {
            var source = MemoryMarshal.Cast<byte, ushort>(frame.Pixels.AsSpan())
                .Slice(y * frame.Width * 4, frame.Width * 4);
            var target = pixels.AsSpan(y * frame.Width * 4, frame.Width * 4);

            for (var i = 0; i < source.Length; i += 4)
            {
                var red = FromHalf[source[i]];
                var green = FromHalf[source[i + 1]];
                var blue = FromHalf[source[i + 2]];

                // A colour outside sRGB has a negative channel. Move it towards grey of the same
                // brightness until it fits.
                var lowest = MathF.Min(red, MathF.Min(green, blue));

                if (lowest < 0)
                {
                    var luminance = 0.2126f * red + 0.7152f * green + 0.0722f * blue;

                    if (luminance > 0)
                    {
                        var keep = luminance / (luminance - lowest);
                        red = luminance + keep * (red - luminance);
                        green = luminance + keep * (green - luminance);
                        blue = luminance + keep * (blue - luminance);
                    }
                    else
                    {
                        red = green = blue = 0;
                    }
                }

                // Compress by the brightest channel, which keeps the hue.
                var highest = MathF.Max(red, MathF.Max(green, blue));

                if (highest > ToneCurve.Knee)
                {
                    var scale = curve.Apply(highest) / highest;
                    red *= scale;
                    green *= scale;
                    blue *= scale;
                }

                target[i] = Encode(blue);
                target[i + 1] = Encode(green);
                target[i + 2] = Encode(red);
                target[i + 3] = byte.MaxValue;
            }
        });

        return new SdrImage(frame.Width, frame.Height, pixels);
    }

    private static byte Encode(float linear) => ToSrgb[(int)(Math.Clamp(linear, 0, 1) * ushort.MaxValue + 0.5f)];

    private static float[] BuildFromHalf()
    {
        var table = new float[ushort.MaxValue + 1];

        for (var bits = 0; bits < table.Length; bits++)
        {
            var value = (float)BitConverter.UInt16BitsToHalf((ushort)bits);

            // Not numbers and infinities would spread through the calculations.
            table[bits] = float.IsFinite(value)
                ? value * ScRgbWhiteNits / ToneCurve.PaperWhiteNits
                : float.IsPositiveInfinity(value) ? ushort.MaxValue : 0;
        }

        return table;
    }

    private static byte[] BuildToSrgb()
    {
        var table = new byte[ushort.MaxValue + 1];

        for (var i = 0; i < table.Length; i++)
        {
            var linear = (double)i / ushort.MaxValue;
            var encoded = linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
            table[i] = (byte)Math.Round(encoded * byte.MaxValue);
        }

        return table;
    }
}
