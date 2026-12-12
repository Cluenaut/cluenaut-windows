using System.Net;
using System.Net.Http;
using System.Text;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

public sealed class TokenExchangeTests
{
    private const string Success = """
        {"access_token":"gc_abc123","token_type":"Bearer","latest_app_version":"1.2.0",
         "upload_options":{"max_pixels":1000000,"max_file_size":200000}}
        """;

    private static async Task<(ExchangeResult Result, Server Server)> ExchangeAsync(
        HttpStatusCode status,
        string body,
        TimeSpan? retryAfter = null)
    {
        var server = new Server(status, body, retryAfter);
        using var client = new HttpClient(server) { BaseAddress = new Uri("https://example.test") };

        var result = await TokenExchange.ExchangeAsync(
            client,
            "the-code",
            "the-verifier",
            "http://127.0.0.1:50000/callback",
            CancellationToken.None);

        return (result, server);
    }

    [Fact]
    public async Task PostsTheFormOfTheContract()
    {
        var (_, server) = await ExchangeAsync(HttpStatusCode.OK, Success);

        Assert.Equal(HttpMethod.Post, server.Method);
        Assert.Equal(new Uri("https://example.test/api/token"), server.Address);
        Assert.Null(server.Authorization);
        Assert.Equal("application/x-www-form-urlencoded", server.ContentType);
        Assert.Equal(
            "grant_type=authorization_code&client_id=cluenaut-tray&code=the-code"
            + "&code_verifier=the-verifier&redirect_uri=http%3A%2F%2F127.0.0.1%3A50000%2Fcallback",
            server.Form);
    }

    [Fact]
    public async Task ReturnsTheTokenTheOptionsAndTheVersion()
    {
        var (result, _) = await ExchangeAsync(HttpStatusCode.OK, Success);

        Assert.True(result.Succeeded);
        Assert.Equal("gc_abc123", result.Token);
        Assert.Equal("1.2.0", result.Settings!.LatestVersion);
        Assert.Equal(1_000_000, result.Settings.UploadOptions.MaxPixels);
        Assert.Equal(200_000, result.Settings.UploadOptions.MaxFileSize);
    }

    [Fact]
    public async Task ReportsAnInvalidGrant()
    {
        var (result, _) = await ExchangeAsync(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");

        Assert.Equal(ExchangeError.InvalidGrant, result.Error);
        Assert.Null(result.Token);
    }

    [Theory]
    [InlineData("""{"error":"invalid_request"}""")]
    [InlineData("""{"error":"unsupported_grant_type"}""")]
    [InlineData("""{"error":"invalid_client"}""")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task ReportsAnotherBadRequest(string body)
    {
        var (result, _) = await ExchangeAsync(HttpStatusCode.BadRequest, body);

        Assert.Equal(ExchangeError.InvalidRequest, result.Error);
    }

    [Fact]
    public async Task ReportsTheRateLimitWithItsDelay()
    {
        var (result, _) = await ExchangeAsync(
            HttpStatusCode.TooManyRequests,
            """{"code":"rate_limited","message":"Slow down."}""",
            TimeSpan.FromSeconds(42));

        Assert.Equal(ExchangeError.RateLimited, result.Error);
        Assert.Equal(TimeSpan.FromSeconds(42), result.RetryAfter);
    }

    [Fact]
    public async Task ReportsTheRateLimitWithoutADelay()
    {
        var (result, _) = await ExchangeAsync(HttpStatusCode.TooManyRequests, "");

        Assert.Equal(ExchangeError.RateLimited, result.Error);
        Assert.Null(result.RetryAfter);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Redirect)]
    public async Task ReportsAServerError(HttpStatusCode status)
    {
        var (result, _) = await ExchangeAsync(status, """{"code":"server_error","message":"Oops."}""");

        Assert.Equal(ExchangeError.ServerError, result.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Sign in to the Wi-Fi</html>")]
    [InlineData("[]")]
    [InlineData("""{"token_type":"Bearer","upload_options":{"max_pixels":1,"max_file_size":1}}""")]
    [InlineData("""{"access_token":"gc_abc","token_type":"Bearer"}""")]
    [InlineData("""{"access_token":"gc_abc","token_type":"mac","upload_options":{"max_pixels":1,"max_file_size":1}}""")]
    [InlineData("""{"access_token":"two words","token_type":"Bearer","upload_options":{"max_pixels":1,"max_file_size":1}}""")]
    [InlineData("""{"access_token":"gc_abc","token_type":"Bearer","upload_options":{"max_pixels":0,"max_file_size":1}}""")]
    public async Task RefusesASuccessThatBreaksTheContract(string body)
    {
        var (result, _) = await ExchangeAsync(HttpStatusCode.OK, body);

        Assert.Equal(ExchangeError.ServerError, result.Error);
        Assert.Null(result.Token);
    }

    [Fact]
    public async Task ReportsAServerThatCannotBeReached()
    {
        using var client = new HttpClient(new Unreachable()) { BaseAddress = new Uri("https://example.test") };

        var result = await TokenExchange.ExchangeAsync(client, "c", "v", "http://127.0.0.1:50000/callback", TestContext.Current.CancellationToken);

        Assert.Equal(ExchangeError.Unreachable, result.Error);
    }

    [Fact]
    public async Task LetsACancellationThrough()
    {
        using var client = new HttpClient(new Unreachable()) { BaseAddress = new Uri("https://example.test") };
        using var cancelled = new CancellationTokenSource(0);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => TokenExchange.ExchangeAsync(client, "c", "v", "http://127.0.0.1:50000/callback", cancelled.Token));
    }

    private sealed class Unreachable : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            token.IsCancellationRequested
                ? Task.FromCanceled<HttpResponseMessage>(token)
                : throw new HttpRequestException("No route to host.");
    }

    private sealed class Server(HttpStatusCode status, string body, TimeSpan? retryAfter) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }

        public Uri? Address { get; private set; }

        public string? Authorization { get; private set; }

        public string? ContentType { get; private set; }

        public string? Form { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Address = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();
            ContentType = request.Content!.Headers.ContentType?.MediaType;
            Form = await request.Content.ReadAsStringAsync(cancellationToken);

            var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };

            if (retryAfter is { } wait)
            {
                response.Headers.RetryAfter = new(wait);
            }

            return response;
        }
    }
}
