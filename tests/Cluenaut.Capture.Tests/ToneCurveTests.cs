using Cluenaut.Capture.Conversion;

namespace Cluenaut.Capture.Tests;

public sealed class ToneCurveTests
{
    // 1000 nits over a paper white of 203.
    private static readonly ToneCurve Bright = new(1000);

    private static float PeakOf(float nits) => nits / ToneCurve.PaperWhiteNits;

    [Theory]
    [InlineData(0f)]
    [InlineData(0.25f)]
    [InlineData(ToneCurve.Knee)]
    public void LeavesBrightnessUpToTheKneeUnchanged(float value)
    {
        Assert.Equal(value, Bright.Apply(value));
    }

    [Fact]
    public void MapsThePeakAndAnythingAboveItToTheBrightestValue()
    {
        Assert.Equal(1f, Bright.Apply(PeakOf(1000)), precision: 4);
        Assert.Equal(1f, Bright.Apply(PeakOf(1000) + 5));
    }

    [Fact]
    public void CompressesBetweenTheKneeAndThePeakWithoutAJumpOrAFall()
    {
        var previous = Bright.Apply(ToneCurve.Knee);

        for (var value = ToneCurve.Knee + 0.05f; value <= PeakOf(1000); value += 0.05f)
        {
            var mapped = Bright.Apply(value);

            Assert.InRange(mapped, previous, 1f);
            Assert.True(mapped - previous < 0.06f, $"jump at {value}");

            previous = mapped;
        }
    }

    [Fact]
    public void LeavesTheKneeWithTheSlopeItArrivedWith()
    {
        const float step = 0.001f;

        var slope = (Bright.Apply(ToneCurve.Knee + step) - ToneCurve.Knee) / step;

        Assert.InRange(slope, 0.98f, 1.02f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-5f)]
    public void AssumesTheDefaultPeakWhenWindowsReportsNone(float reported)
    {
        var unknown = new ToneCurve(reported);
        var assumed = new ToneCurve(ToneCurve.DefaultPeakNits);

        Assert.Equal(assumed.Apply(3f), unknown.Apply(3f));
    }

    [Theory]
    [InlineData(100f)]
    [InlineData(ToneCurve.PaperWhiteNits)]
    public void OnlyClampsWhenThePeakIsNoBrighterThanPaperWhite(float nits)
    {
        var curve = new ToneCurve(nits);

        Assert.Equal(0.7f, curve.Apply(0.7f));
        Assert.Equal(1f, curve.Apply(1f));
        Assert.Equal(1f, curve.Apply(4f));
    }

    [Fact]
    public void KeepsADimmerMonitorsRangeWithinTheSameShape()
    {
        var dim = new ToneCurve(400);

        Assert.Equal(1f, dim.Apply(PeakOf(400)), precision: 4);
        Assert.True(dim.Apply(1.5f) > Bright.Apply(1.5f), "a lower peak leaves less to compress, so it stays brighter");
    }
}
