using System.Net;
using System.Text;
using Cluenaut.Tray.Store;
using Cluenaut.Capture.Programs;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.Tests;

public sealed class HttpCaptureUploaderTests : IDisposable
{
    private const string Token = "a-test-token";
    private const string Id = "0192f0c4-7c1a-7b3e-9a4d-2f6b8c1d5e90";

    private readonly List<string> _log = [];
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task PostsTheCaptureWithTheToken()
    {
        var server = new Server(HttpStatusCode.Created, $$"""{"capture_id":"{{Id}}"}""");

        await UploadAsync(server, Capture());

        Assert.Equal(HttpMethod.Post, server.Method);
        Assert.Equal(new Uri("https://example.test/api/notes"), server.Address);
        Assert.Equal($"Bearer {Token}", server.Authorization);
        Assert.Equal(["image", "capture_id", "executable_title", "executable", "captured_at"], server.Parts.Keys);
        Assert.Equal([1, 2, 3], server.Parts["image"].Content);
        Assert.Equal("image/webp", server.Parts["image"].Type);
        Assert.Equal("form-data; name=\"image\"; filename=\"capture.webp\"", server.Parts["image"].Disposition);
        Assert.Equal(Id, server.Text("capture_id"));
        Assert.Equal("Queen's Domain — Ünïcode", server.Text("executable_title"));
        Assert.Equal("game.exe", server.Text("executable"));
        Assert.Equal("2026-11-30T01:37:59+01:00", server.Text("captured_at"));
    }

    [Fact]
    public async Task SendsTheSteamTitleWhenThereIsOne()
    {
        var server = new Server(HttpStatusCode.Created, $$"""{"capture_id":"{{Id}}"}""");
        var capture = Capture() with { Program = new ProgramDetails("Game", "game.exe", "The Steam Title") };

        await UploadAsync(server, capture);

        Assert.Equal("The Steam Title", server.Text("steam_title"));
    }

    [Fact]
    public async Task LeavesOutAnUnknownExecutable()
    {
        var server = new Server(HttpStatusCode.Created, $$"""{"capture_id":"{{Id}}"}""");

        await UploadAsync(server, Capture(executable: null));

        Assert.DoesNotContain("executable", server.Parts.Keys);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.OK)]
    public async Task IsConfirmedByTheCaptureIdInTheAnswer(HttpStatusCode status)
    {
        var server = new Server(status, $$"""{"capture_id":"{{Id}}"}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.Confirmed, actual.Status);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Sign in to the Wi-Fi</html>")]
    [InlineData("""{"capture_id":"another"}""")]
    [InlineData("""["capture_id"]""")]
    public async Task KeepsACaptureThatTheAnswerDoesNotConfirm(string body)
    {
        var actual = await UploadAsync(new Server(HttpStatusCode.OK, body), Capture());

        Assert.Equal(UploadStatus.TryLater, actual.Status);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(413)]
    [InlineData(422)]
    public async Task IsRejectedByAClientError(int status)
    {
        var server = new Server((HttpStatusCode)status, """{"code":"invalid_request","message":"No."}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.Rejected, actual.Status);
        Assert.Contains($"{status} invalid_request", Assert.Single(_log));
    }

    [Theory]
    [InlineData(302)]
    [InlineData(502)]
    [InlineData(503)]
    public async Task TriesAgainAfterAnErrorThatCanPass(int status)
    {
        var actual = await UploadAsync(new Server((HttpStatusCode)status, ""), Capture());

        Assert.Equal(UploadStatus.TryLater, actual.Status);
        Assert.Equal(status.ToString(), actual.Reason);
    }

    [Fact]
    public async Task ReportsARefusedTokenAsUnauthorized()
    {
        var server = new Server(HttpStatusCode.Unauthorized, """{"code":"unauthorized","message":"Sign in again."}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.Unauthorized, actual.Status);
    }

    [Fact]
    public async Task ReportsAServerErrorForOneRetry()
    {
        var server = new Server(HttpStatusCode.InternalServerError, """{"code":"server_error","message":"No."}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.ServerError, actual.Status);
        Assert.Equal("500 server_error", actual.Reason);
    }

    [Fact]
    public async Task ReportsAFullQuotaWithTheLimitThatWasReached()
    {
        var server = new Server(
            HttpStatusCode.InsufficientStorage,
            $$"""{"code":"tier_full","message":"Full.","limit":"bytes","quota":{{QuotaJson}}}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.TierFull, actual.Status);
        Assert.Equal("507 tier_full, bytes", actual.Reason);
        Assert.Equal(new Quota(new Usage(12, 50), new Usage(900, 1000), new UploadRate(30, 4, null)), actual.Quota);
    }

    [Fact]
    public async Task ReportsTheQuotaOfAConfirmedUpload()
    {
        var server = new Server(HttpStatusCode.Created, $$"""{"capture_id":"{{Id}}","quota":{{QuotaJson}}}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.Confirmed, actual.Status);
        Assert.Equal(12, actual.Quota!.Images.Used);
    }

    [Theory]
    [InlineData("\"quota\":\"odd\"")]
    [InlineData("\"quota\":{\"images\":{\"used\":1}}")]
    [InlineData("\"quota\":null")]
    public async Task ConfirmsAnUploadWhoseQuotaIsOdd(string quota)
    {
        var server = new Server(HttpStatusCode.Created, $$"""{"capture_id":"{{Id}}",{{quota}}}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.Confirmed, actual.Status);
        Assert.Null(actual.Quota);
    }

    [Fact]
    public async Task ReportsHowLongToWaitAfterARateLimitFromTheHeader()
    {
        var server = new Server(HttpStatusCode.TooManyRequests, $$"""{"code":"rate_limited","retry_after":30,"quota":{{QuotaJson}}}""")
        {
            RetryAfter = TimeSpan.FromSeconds(90),
        };

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(UploadStatus.RateLimited, actual.Status);
        Assert.Equal(TimeSpan.FromSeconds(90), actual.RetryAfter);
        Assert.NotNull(actual.Quota);
    }

    [Fact]
    public async Task ReportsHowLongToWaitAfterARateLimitFromTheBody()
    {
        var server = new Server(HttpStatusCode.TooManyRequests, """{"code":"rate_limited","retry_after":30}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(TimeSpan.FromSeconds(30), actual.RetryAfter);
    }

    [Fact]
    public async Task WorksOutTheWaitFromTheQuotaWhenTheServerGivesNone()
    {
        var resets = DateTimeOffset.UtcNow.AddMinutes(10).ToString("O");
        var server = new Server(
            HttpStatusCode.TooManyRequests,
            "{\"code\":\"rate_limited\",\"quota\":{\"images\":{\"used\":1,\"limit\":5},\"bytes\":{\"used\":1,\"limit\":5},"
            + "\"uploads\":{\"limit\":30,\"remaining\":0,\"resets_at\":\"" + resets + "\"}}}");

        var actual = await UploadAsync(server, Capture());

        Assert.InRange(actual.RetryAfter!.Value, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
    }

    [Fact]
    public async Task LeavesTheWaitToTheQueueWhenNothingSaysHowLong()
    {
        var actual = await UploadAsync(new Server(HttpStatusCode.TooManyRequests, ""), Capture());

        Assert.Equal(UploadStatus.RateLimited, actual.Status);
        Assert.Null(actual.RetryAfter);
    }

    private const string QuotaJson =
        """{"images":{"used":12,"limit":50},"bytes":{"used":900,"limit":1000},"uploads":{"limit":30,"remaining":4,"resets_at":null}}""";


    [Fact]
    public async Task GivesTheServersCodeAsTheReason()
    {
        var server = new Server(HttpStatusCode.InsufficientStorage, """{"code":"tier_full","message":"Full."}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal("507 tier_full", actual.Reason);
    }

    [Fact]
    public async Task GivesTheRejectionAsTheReason()
    {
        var server = new Server(HttpStatusCode.UnprocessableEntity, """{"code":"invalid_request","message":"No."}""");

        var actual = await UploadAsync(server, Capture());

        Assert.Equal("422 invalid_request", actual.Reason);
    }

    [Fact]
    public async Task ReportsHowLongTheServerAsksToWait()
    {
        var server = new Server(HttpStatusCode.TooManyRequests, "") { RetryAfter = TimeSpan.FromSeconds(90) };

        var actual = await UploadAsync(server, Capture());

        Assert.Equal(TimeSpan.FromSeconds(90), actual.RetryAfter);
    }

    [Fact]
    public async Task SendsNothingWithoutAToken()
    {
        var server = new Server(HttpStatusCode.Created, "");

        var actual = await UploadAsync(server, Capture(), token: null);

        Assert.Equal(UploadStatus.TryLater, actual.Status);
        Assert.Equal("not connected", actual.Reason);
        Assert.Null(server.Address);
    }

    [Theory]
    [InlineData(201)]
    [InlineData(401)]
    [InlineData(422)]
    [InlineData(500)]
    public async Task NeverLogsTheToken(int status)
    {
        await UploadAsync(new Server((HttpStatusCode)status, ""), Capture());

        Assert.NotEmpty(_log);
        Assert.All(_log, line => Assert.DoesNotContain(Token, line));
    }

    private StoredCapture Capture(string? executable = "game.exe", bool withImage = true)
    {
        Directory.CreateDirectory(_folder);
        var image = Path.Combine(_folder, Id + ".webp");

        if (withImage)
        {
            File.WriteAllBytes(image, [1, 2, 3]);
        }

        return new StoredCapture(
            Guid.Parse(Id),
            "a@example.com",
            new DateTimeOffset(2026, 11, 30, 1, 37, 59, 249, TimeSpan.FromHours(1)),
            new ProgramDetails("Queen's Domain — Ünïcode", executable),
            image,
            3);
    }

    [Fact]
    public async Task RejectsACaptureWhoseImageIsMissingWithoutCallingTheServer()
    {
        var server = new Server(HttpStatusCode.Created, $$"""{"capture_id":"{{Id}}"}""");

        var actual = await UploadAsync(server, Capture(withImage: false));

        Assert.Equal(UploadStatus.Rejected, actual.Status);
        Assert.Null(server.Method);
    }

    private async Task<UploadResult> UploadAsync(Server server, StoredCapture capture, string? token = Token)
    {
        using var client = new HttpClient(server) { BaseAddress = new Uri("https://example.test") };
        var uploader = new HttpCaptureUploader(client, () => token, _log.Add);

        return await uploader.UploadAsync(capture, TestContext.Current.CancellationToken);
    }

    private sealed record Part(byte[] Content, string? Type, string Disposition);

    /// <summary>Records the request, and gives the same answer to it.</summary>
    private sealed class Server(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public TimeSpan? RetryAfter { get; init; }

        public HttpMethod? Method { get; private set; }

        public Uri? Address { get; private set; }

        public string? Authorization { get; private set; }

        public Dictionary<string, Part> Parts { get; } = [];

        public string Text(string name) => Encoding.UTF8.GetString(Parts[name].Content);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            Address = request.RequestUri;
            Authorization = request.Headers.Authorization?.ToString();

            foreach (var part in Assert.IsType<MultipartFormDataContent>(request.Content))
            {
                var disposition = part.Headers.ContentDisposition!;
                Parts.Add(
                    disposition.Name!.Trim('"'),
                    new Part(
                        await part.ReadAsByteArrayAsync(cancellationToken),
                        part.Headers.ContentType?.MediaType,
                        disposition.ToString()));
            }

            var response = new HttpResponseMessage(status) { Content = new StringContent(body) };

            if (RetryAfter is { } wait)
            {
                response.Headers.RetryAfter = new(wait);
            }

            return response;
        }
    }
}
