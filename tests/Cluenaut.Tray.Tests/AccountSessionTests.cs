using System.Net;
using System.Net.Http;
using Cluenaut.Capture.Compression;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

/// <summary>Uses its own temporary token file and a stub for the server.</summary>
public sealed class AccountSessionTests : IDisposable
{
    private const string Account =
        """{"email":"a@example.com","latest_app_version":"1.2.0","upload_options":{"max_pixels":11059200,"max_file_size":2097152},"quota":{"images":{"used":1,"limit":10},"bytes":{"used":1,"limit":10},"uploads":{"limit":30,"remaining":29,"resets_at":"2026-12-03T10:00:00+00:00"}}}""";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());
    private readonly List<string?> _kept = [];

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private readonly List<string> _requests = [];
    private DeviceTokenStore _tokens = null!;

    private sealed class Stub(Func<HttpResponseMessage> answer, List<string> requests) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath} {request.Headers.Authorization}");

            return Task.FromResult(answer());
        }
    }

    private AccountSession SignedIn(Func<HttpResponseMessage> answer, string? savedEmail = null) =>
        Session(answer, signedIn: true, savedEmail);

    private AccountSession Session(Func<HttpResponseMessage> answer, bool signedIn, string? savedEmail = null)
    {
        var tokens = new DeviceTokenStore(Path.Combine(_folder, "token"));

        if (signedIn)
        {
            tokens.Save("gc_test");
        }

        _tokens = tokens;

        return new AccountSession(
            new HttpClient(new Stub(answer, _requests)) { BaseAddress = new Uri("https://server.test/") },
            tokens,
            _ => { },
            () => savedEmail,
            _kept.Add);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body) };

    [Fact]
    public async Task LearnsAndKeepsTheEmailFromTheServer()
    {
        var session = SignedIn(() => Json(HttpStatusCode.OK, Account));

        Assert.Null(session.Email);

        await session.RefreshAsync(CancellationToken.None);

        Assert.Equal("a@example.com", session.Email);
        Assert.Equal(["a@example.com"], _kept);
        Assert.True(session.Contact!.Reached);
    }

    [Fact]
    public async Task SaysWhyTheServerWasNotReached()
    {
        var session = SignedIn(() => Json(HttpStatusCode.ServiceUnavailable, "{}"));

        await session.RefreshAsync(CancellationToken.None);

        Assert.False(session.Contact!.Reached);
        Assert.Equal("the server answered 503", session.Contact.Problem);
        Assert.Null(session.Email);
    }

    [Fact]
    public async Task SaysWhenAnAnswerIsNotTheServers()
    {
        var session = SignedIn(() => Json(HttpStatusCode.OK, "<html>Sign in to the Wi-Fi</html>"));

        await session.RefreshAsync(CancellationToken.None);

        Assert.Equal("the answer was not the server's", session.Contact!.Problem);
    }

    [Fact]
    public async Task SaysWhyAConnectionFailed()
    {
        var session = SignedIn(() => throw new HttpRequestException("No such host is known."));

        await session.RefreshAsync(CancellationToken.None);

        Assert.Equal("the server is unreachable (No such host is known.)", session.Contact!.Problem);
    }

    [Fact]
    public async Task TakesTheOptionsTheVersionAndTheQuotaFromTheServer()
    {
        var session = SignedIn(() => Json(HttpStatusCode.OK, Account));

        Assert.True(await session.RefreshAsync(CancellationToken.None));

        Assert.Equal(11_059_200, session.Options.MaxPixels);
        Assert.Equal(2_097_152, session.Options.MaxFileSize);
        Assert.Equal("1.2.0", session.LatestVersion);
        Assert.NotNull(session.Quota);
        Assert.Equal(["GET /api/me Bearer gc_test"], _requests);
    }

    [Fact]
    public async Task AsksNothingWithoutAToken()
    {
        var session = Session(() => Json(HttpStatusCode.OK, Account), signedIn: false);

        Assert.False(await session.RefreshAsync(CancellationToken.None));

        Assert.Empty(_requests);
        Assert.False(session.IsSignedIn);
    }

    [Fact]
    public async Task UsesTheKeptEmailWhileTheServerDoesNotAnswer()
    {
        var session = SignedIn(() => throw new HttpRequestException("offline"), savedEmail: "kept@example.com");

        Assert.Equal("kept@example.com", session.Email);

        Assert.True(await session.RefreshAsync(CancellationToken.None));

        Assert.Equal("kept@example.com", session.Email);
        Assert.True(session.IsSignedIn);
        Assert.False(session.WasRefused);
    }

    [Fact]
    public void KnowsNoEmailWhenSignedOutEvenIfOneWasKept()
    {
        var session = Session(() => Json(HttpStatusCode.OK, Account), signedIn: false, savedEmail: "kept@example.com");

        Assert.Null(session.Email);
    }

    [Fact]
    public async Task KeepsTheOptionsItHasWhenTheServerFails()
    {
        var session = SignedIn(() => Json(HttpStatusCode.OK, Account));
        await session.RefreshAsync(CancellationToken.None);

        var failing = SignedIn(() => Json(HttpStatusCode.InternalServerError, "{}"));
        await failing.RefreshAsync(CancellationToken.None);

        Assert.Equal(11_059_200, session.Options.MaxPixels);
        Assert.Equal(new UploadOptions(), failing.Options);
    }

    [Fact]
    public async Task DisconnectsWhenTheServerRefusesTheToken()
    {
        var session = SignedIn(() => Json(HttpStatusCode.Unauthorized, "{}"), savedEmail: "kept@example.com");

        Assert.False(await session.RefreshAsync(CancellationToken.None));

        Assert.False(session.IsSignedIn);
        Assert.True(session.WasRefused);
        Assert.Null(session.Email);
        Assert.Null(session.Quota);
        Assert.Null(_tokens.Read());
        Assert.Equal([(string?)null], _kept);
    }

    [Fact]
    public async Task ForgetsTheEmailAndTheQuotaOfTheAccountItWasRefusedFor()
    {
        var accepted = true;
        var session = SignedIn(() => accepted ? Json(HttpStatusCode.OK, Account) : Json(HttpStatusCode.Unauthorized, "{}"));
        await session.RefreshAsync(CancellationToken.None);

        Assert.Equal("a@example.com", session.Email);
        Assert.NotNull(session.Quota);

        accepted = false;
        await session.RefreshAsync(CancellationToken.None);

        Assert.Null(session.Email);
        Assert.Null(session.Quota);
        Assert.Null(_kept[^1]);
    }

    [Fact]
    public async Task LetsACancelledRefreshEndTheCaller()
    {
        using var cancel = new CancellationTokenSource();
        var session = SignedIn(() =>
        {
            cancel.Cancel();

            throw new TaskCanceledException();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.RefreshAsync(cancel.Token));

        Assert.True(session.IsSignedIn);
    }

    [Fact]
    public async Task RevokesTheTokenAtTheServerThenRemovesItFromThePc()
    {
        var session = SignedIn(() => Json(HttpStatusCode.NoContent, ""), savedEmail: "kept@example.com");

        var revoked = await session.SignOutAsync(CancellationToken.None);

        Assert.True(revoked);
        Assert.Equal(["DELETE /api/token Bearer gc_test"], _requests);
        Assert.False(session.IsSignedIn);
        Assert.Null(_tokens.Read());
        Assert.Null(session.Email);
        Assert.False(session.WasRefused);
        Assert.Equal([(string?)null], _kept);
    }

    [Fact]
    public async Task CountsATokenTheServerDoesNotKnowAsRevoked()
    {
        var session = SignedIn(() => Json(HttpStatusCode.Unauthorized, "{}"));

        Assert.True(await session.SignOutAsync(CancellationToken.None));
        Assert.False(session.IsSignedIn);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task RemovesTheTokenFromThePcEvenWhenTheServerDoesNotRevokeIt(HttpStatusCode status)
    {
        var session = SignedIn(() => Json(status, "{}"));

        Assert.False(await session.SignOutAsync(CancellationToken.None));

        Assert.False(session.IsSignedIn);
        Assert.Null(_tokens.Read());
    }

    [Fact]
    public async Task RemovesTheTokenFromThePcEvenWhenTheServerCannotBeReached()
    {
        var session = SignedIn(() => throw new HttpRequestException("offline"));

        Assert.False(await session.SignOutAsync(CancellationToken.None));

        Assert.False(session.IsSignedIn);
        Assert.Null(_tokens.Read());
    }

    [Fact]
    public async Task SendsNothingWhenSigningOutWithoutAToken()
    {
        var session = Session(() => Json(HttpStatusCode.NoContent, ""), signedIn: false);

        Assert.True(await session.SignOutAsync(CancellationToken.None));

        Assert.Empty(_requests);
    }
}
