using System.Net;
using System.Net.Http;
using System.Text;
using System.Web;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

/// <summary>The whole flow with the browser played by the test, and the server by a stub.</summary>
public sealed class BrowserSignInTests
{
    private const string Success = """
        {"access_token":"gc_abc123","token_type":"Bearer","latest_app_version":"1.2.0",
         "upload_options":{"max_pixels":1000000,"max_file_size":200000}}
        """;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>A browser that comes back to the listener with the query that <paramref name="answer"/> builds.</summary>
    private static Func<Uri, bool> Browser(Func<string, string> answer, List<Uri>? opened = null) => address =>
    {
        opened?.Add(address);

        var query = HttpUtility.ParseQueryString(address.Query);
        var redirect = query["redirect_uri"]!;
        var state = query["state"]!;

        _ = Task.Run(async () =>
        {
            using var client = new HttpClient();
            using var response = await client.GetAsync($"{redirect}?{answer(state)}", Cancel);
        });

        return true;
    };

    private static HttpClient Server(HttpStatusCode status, string body) =>
        new(new Stub(status, body)) { BaseAddress = new Uri("https://example.test") };

    private static Task<SignInResult> RunAsync(
        HttpClient client,
        Func<Uri, bool> browser,
        TimeSpan? timeout = null,
        CancellationToken? cancel = null) =>
        BrowserSignIn.RunAsync(client, "My PC", browser, timeout ?? Limit, cancel ?? Cancel);

    [Fact]
    public async Task ConnectsWhenTheBrowserBringsACodeTheServerAccepts()
    {
        using var client = Server(HttpStatusCode.OK, Success);

        var result = await RunAsync(client, Browser(state => $"code=c&state={state}"));

        Assert.Equal(SignInOutcome.Signed, result.Outcome);
        Assert.Equal("gc_abc123", result.Exchange!.Token);
    }

    [Fact]
    public async Task OpensTheApprovalPageWithTheDeviceNameAndTheListenersAddress()
    {
        var opened = new List<Uri>();
        using var client = Server(HttpStatusCode.OK, Success);

        await RunAsync(client, Browser(state => $"code=c&state={state}", opened));

        var address = Assert.Single(opened);
        var query = HttpUtility.ParseQueryString(address.Query);

        Assert.Equal("https://example.test/devices/authorize", address.GetLeftPart(UriPartial.Path));
        Assert.Equal("My PC", query["device_name"]);
        Assert.StartsWith("http://127.0.0.1:", query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);
    }

    [Fact]
    public void WaitsTwoMinutesForTheBrowser()
    {
        Assert.Equal(TimeSpan.FromMinutes(2), BrowserSignIn.Timeout);
    }

    [Fact]
    public async Task SaysTheUserRefusedOnTheApprovalPage()
    {
        using var client = Server(HttpStatusCode.OK, Success);

        var result = await RunAsync(client, Browser(state => $"error=access_denied&state={state}"));

        Assert.Equal(SignInOutcome.Denied, result.Outcome);
        Assert.Null(result.Exchange);
    }

    [Fact]
    public async Task SaysWhenTheBrowserCannotBeOpened()
    {
        using var client = Server(HttpStatusCode.OK, Success);

        var result = await RunAsync(client, _ => false);

        Assert.Equal(SignInOutcome.BrowserFailed, result.Outcome);
    }

    [Fact]
    public async Task TimesOutWhenNobodyApproves()
    {
        using var client = Server(HttpStatusCode.OK, Success);

        var result = await RunAsync(client, _ => true, TimeSpan.FromMilliseconds(200));

        Assert.Equal(SignInOutcome.TimedOut, result.Outcome);
    }

    [Fact]
    public async Task ThrowsWhenTheUserCancels()
    {
        using var client = Server(HttpStatusCode.OK, Success);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Cancel);

        var waiting = RunAsync(client, _ =>
        {
            cancelled.Cancel();

            return true;
        }, cancel: cancelled.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task ReportsWhyTheServerRefusedTheCode()
    {
        using var client = Server(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");

        var result = await RunAsync(client, Browser(state => $"code=c&state={state}"));

        Assert.Equal(SignInOutcome.ExchangeFailed, result.Outcome);
        Assert.Equal(ExchangeError.InvalidGrant, result.Exchange!.Error);
        Assert.Null(result.Exchange.Token);
    }

    [Fact]
    public async Task IgnoresACallbackWithAnotherStateAndWaitsForTheRightOne()
    {
        using var client = Server(HttpStatusCode.OK, Success);

        var result = await RunAsync(
            client,
            Browser(state => $"code=evil&state=not-{state}"),
            TimeSpan.FromMilliseconds(500));

        Assert.Equal(SignInOutcome.TimedOut, result.Outcome);
    }

    private sealed class Stub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) });
    }
}
