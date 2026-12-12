using System.Web;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

public sealed class CallbackResultTests
{
    private const string State = "the-state";

    private static CallbackResult Read(string query) => CallbackResult.Read(HttpUtility.ParseQueryString(query), State);

    [Fact]
    public void AcceptsACodeWithTheState()
    {
        var result = Read($"code=the-code&state={State}");

        Assert.Equal(CallbackKind.Code, result.Kind);
        Assert.Equal("the-code", result.Code);
    }

    [Fact]
    public void ReportsARefusalWithTheState()
    {
        var result = Read($"error=access_denied&state={State}");

        Assert.Equal(CallbackKind.Denied, result.Kind);
        Assert.Null(result.Code);
    }

    [Theory]
    [InlineData("code=the-code")]
    [InlineData("code=the-code&state=")]
    [InlineData("code=the-code&state=another")]
    [InlineData("code=the-code&state=THE-STATE")]
    [InlineData("code=the-code&state=the-state-and-more")]
    [InlineData("error=access_denied")]
    [InlineData("error=access_denied&state=another")]
    public void RefusesAnythingWithoutTheState(string query)
    {
        var result = Read(query);

        Assert.Equal(CallbackKind.Invalid, result.Kind);
        Assert.Null(result.Code);
    }

    [Theory]
    [InlineData("state=the-state")]
    [InlineData("code=&state=the-state")]
    [InlineData("error=server_error&state=the-state")]
    [InlineData("code=the-code&error=server_error&state=the-state")]
    public void RefusesAnAnswerWithNeitherACodeNorARefusal(string query)
    {
        Assert.Equal(CallbackKind.Invalid, Read(query).Kind);
    }
}
