namespace Cluenaut.Capture.Conversion;

/// <summary>
/// Fits HDR brightness into SDR. Values are linear and relative to paper white: 1 is paper white on
/// the way in, and the brightest SDR value on the way out. Brightness up to the knee is unchanged;
/// above it, a logarithmic curve compresses everything up to the peak.
/// </summary>
public sealed class ToneCurve
{
    /// <summary>The HDR reference white of ITU-R BT.2408, in nits.</summary>
    public const float PaperWhiteNits = 203;

    /// <summary>The peak brightness assumed when Windows reports none, in nits.</summary>
    public const float DefaultPeakNits = 1000;

    /// <summary>Where compression starts.</summary>
    public const float Knee = 0.5f;

    // The share of the SDR range left above the knee.
    private const double Headroom = 1 - Knee;

    private readonly float _peak;
    private readonly double _strength;
    private readonly double _logAtPeak;

    public ToneCurve(float peakNits)
    {
        _peak = (peakNits > 0 ? peakNits : DefaultPeakNits) / PaperWhiteNits;

        // A peak no brighter than paper white leaves nothing to compress.
        if (_peak > 1)
        {
            _strength = FindStrength(_peak - Knee);
            _logAtPeak = Math.Log(1 + _strength * (_peak - Knee));
        }
    }

    public float Apply(float value)
    {
        if (_peak <= 1)
        {
            return Math.Min(value, 1);
        }

        if (value <= Knee)
        {
            return value;
        }

        if (value >= _peak)
        {
            return 1;
        }

        return (float)(Knee + Headroom * Math.Log(1 + _strength * (value - Knee)) / _logAtPeak);
    }

    /// <summary>
    /// The strength with which the curve leaves the knee with the same slope as below it, and reaches 1
    /// at the peak: the positive solution of <c>headroom × s = ln(1 + s × span)</c>, found by
    /// bisection.
    /// </summary>
    private static double FindStrength(double span)
    {
        bool IsTooHigh(double strength) => Headroom * strength > Math.Log(1 + strength * span);

        double low = 0;
        double high = 1;

        while (!IsTooHigh(high))
        {
            high *= 2;
        }

        for (var i = 0; i < 100; i++)
        {
            var middle = (low + high) / 2;

            if (IsTooHigh(middle))
            {
                high = middle;
            }
            else
            {
                low = middle;
            }
        }

        // The upper end, which is never 0.
        return high;
    }
}
