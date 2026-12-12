using Cluenaut.Tray.SignIn;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.Tests;

public sealed class ServerAnswerTests
{
    private const string Options =
        "\"upload_options\":{\"max_pixels\":8294400,\"max_file_size\":614400,\"webp_quality\":90,\"min_webp_quality\":0}";

    private static ServerSettings? Settings(string quota) =>
        ServerAnswer.Parse("{\"email\":\"a@example.com\",\"latest_app_version\":\"1.2.0\"," + Options + quota + "}")?.Settings();

    [Fact]
    public void IgnoresTheQualityEarlierServersSent()
    {
        Assert.Equal(new Cluenaut.Capture.Compression.UploadOptions(8294400, 614400), Settings("")!.UploadOptions);
    }

    [Fact]
    public void ReadsTheQuotaOfTheAccount()
    {
        var settings = Settings(
            ",\"quota\":{\"images\":{\"used\":3,\"limit\":50},\"bytes\":{\"used\":1000,\"limit\":2000},"
            + "\"uploads\":{\"limit\":30,\"remaining\":29,\"resets_at\":\"2026-12-03T10:00:00Z\"}}");

        Assert.Equal(
            new Quota(
                new Usage(3, 50),
                new Usage(1000, 2000),
                new UploadRate(30, 29, new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero))),
            settings!.Quota);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"quota\":null")]
    [InlineData(",\"quota\":\"full\"")]
    [InlineData(",\"quota\":{\"images\":{\"used\":-1,\"limit\":50}}")]
    public void LeavesOutAMissingOrOddQuotaWithoutLosingTheRest(string quota)
    {
        var settings = Settings(quota);

        Assert.NotNull(settings);
        Assert.Null(settings.Quota);
        Assert.Equal("a@example.com", settings.Email);
    }

    [Theory]
    [InlineData(49, 1999, 1, true)]
    [InlineData(50, 0, 1, false)]
    [InlineData(10, 1999, 2, false)]
    [InlineData(10, 1998, 2, true)]
    public void WorksOutWhetherACaptureFits(int images, int bytes, int size, bool fits)
    {
        var quota = new Quota(new Usage(images, 50), new Usage(bytes, 2000), new UploadRate(30, 1, null));

        Assert.Equal(fits, quota.Allows(size));
    }
}
