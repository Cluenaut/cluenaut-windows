namespace Cluenaut.Tray.Tests;

public sealed class UpdateNoticeTests
{
    private static readonly Version Current = new(1, 0, 0, 0);

    [Theory]
    [InlineData(null)]
    [InlineData("not a version")]
    [InlineData("1.0.0")]
    [InlineData("0.9.0")]
    public void SaysNothingWithoutANewerVersion(string? latest)
    {
        Assert.Null(UpdateNotice.Newer(latest, Current));
        Assert.Null(new UpdateNotice(Current).Announce(latest));
    }

    [Fact]
    public void AnnouncesANewerVersionOnce()
    {
        var notice = new UpdateNotice(Current);

        Assert.Equal("Version 1.2.0 is available. Download it from the tray menu.", notice.Announce("1.2.0"));
        Assert.Null(notice.Announce("1.2.0"));
    }

    [Fact]
    public void AnnouncesAnEvenNewerVersionAgain()
    {
        var notice = new UpdateNotice(Current);
        notice.Announce("1.2.0");

        Assert.Equal("Version 1.3.0 is available. Download it from the tray menu.", notice.Announce("1.3.0"));
    }
}
