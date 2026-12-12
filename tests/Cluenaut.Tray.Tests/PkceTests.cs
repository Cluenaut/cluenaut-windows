using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

public sealed class PkceTests
{
    [Fact]
    public void ComputesTheChallengeOfRfc7636()
    {
        // The example of RFC 7636, appendix B.
        Assert.Equal(
            "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
            Pkce.ChallengeFor("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
    }

    [Fact]
    public void CreatesAVerifierWhoseChallengeMatches()
    {
        var pkce = Pkce.Create();

        Assert.Equal(Pkce.ChallengeFor(pkce.Verifier), pkce.Challenge);
    }

    [Fact]
    public void CreatesValuesOfTheAllowedLengthAndAlphabet()
    {
        var pkce = Pkce.Create();

        foreach (var value in new[] { pkce.Verifier, pkce.State, pkce.Challenge })
        {
            Assert.Equal(43, value.Length);
            Assert.All(value, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'));
        }
    }

    [Fact]
    public void CreatesNewValuesEachTime()
    {
        var first = Pkce.Create();
        var second = Pkce.Create();

        Assert.NotEqual(first.Verifier, second.Verifier);
        Assert.NotEqual(first.State, second.State);
        Assert.NotEqual(first.Verifier, first.State);
    }

    [Fact]
    public void BuildsTheAuthorizeAddressOfTheContract()
    {
        var pkce = Pkce.Create();

        var address = BrowserSignIn.AuthorizeAddress(
            new Uri("https://example.test"),
            "http://127.0.0.1:50000/callback",
            pkce,
            "MY PC & more");

        Assert.Equal("https://example.test/devices/authorize", address.GetLeftPart(UriPartial.Path));

        var query = System.Web.HttpUtility.ParseQueryString(address.Query);
        Assert.Equal("code", query["response_type"]);
        Assert.Equal("cluenaut-tray", query["client_id"]);
        Assert.Equal("http://127.0.0.1:50000/callback", query["redirect_uri"]);
        Assert.Equal(pkce.Challenge, query["code_challenge"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal(pkce.State, query["state"]);
        Assert.Equal("MY PC & more", query["device_name"]);
        // The verifier stays on the PC until the exchange.
        Assert.DoesNotContain(pkce.Verifier, address.Query);
    }
}
