using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

public sealed class ResultPageTests
{
    [Fact]
    public void ShowsTheTitleAndTheMessage()
    {
        var html = ResultPage.Html(ResultTone.Good, "Connected", "Go back to the game.");

        Assert.Contains("<h1>Connected</h1>", html);
        Assert.Contains("<p>Go back to the game.</p>", html);
    }

    [Fact]
    public void EncodesWhatItShows()
    {
        var html = ResultPage.Html(ResultTone.Bad, "<b>x</b>", "a & <script>alert(1)</script>");

        Assert.DoesNotContain("<b>x</b>", html);
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;", html);
        Assert.Contains("a &amp; &lt;script&gt;", html);
    }

    [Fact]
    public void LoadsNothingFromOutside()
    {
        foreach (var tone in Enum.GetValues<ResultTone>())
        {
            AssertSelfContained(ResultPage.Html(tone, "t", "m"));
        }
    }

    private static void AssertSelfContained(string html)
    {
        Assert.DoesNotContain("http://", html);
        Assert.DoesNotContain("https://", html);
        Assert.DoesNotContain("src=", html);
        Assert.DoesNotContain("@import", html);
        Assert.StartsWith("<!DOCTYPE html>", html);
    }

    [Fact]
    public void ReplacesItsOwnAddressSoTheCodeDoesNotStay()
    {
        Assert.Contains("history.replaceState", ResultPage.Html(ResultTone.Good, "t", "m"));
    }

    [Fact]
    public void DiffersByToneInColour()
    {
        Assert.NotEqual(
            ResultPage.Html(ResultTone.Good, "t", "m"),
            ResultPage.Html(ResultTone.Bad, "t", "m"));
    }

    [Fact]
    public void PolicyAllowsNoExternalSource()
    {
        Assert.StartsWith("default-src 'none'", ResultPage.ContentSecurityPolicy);
        Assert.DoesNotContain("http", ResultPage.ContentSecurityPolicy);
    }
}
