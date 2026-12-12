using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cluenaut.Tray.Store;

namespace Cluenaut.Tray.Upload;

/// <summary>Sends a capture to <c>POST /api/notes</c>.</summary>
/// <param name="client">Made by <see cref="CreateClient"/>, except in tests.</param>
/// <param name="readToken">Reads the token to send, or null if there is none.</param>
/// <param name="log">Receives a line about each attempt, without any secret.</param>
internal sealed class HttpCaptureUploader(HttpClient client, Func<string?> readToken, Action<string> log)
    : ICaptureUploader
{
    // Far more than the server's answers need.
    private const int MaxResponseLength = 64 * 1024;

    public static HttpClient CreateClient(Uri server)
    {
        var handler = new SocketsHttpHandler
        {
            // A redirect would drop the token or the image: the server's address is exact.
            AllowAutoRedirect = false,
            UseCookies = false,
            // So that a change of the server's IP address is noticed while the app runs for days.
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };

        return new HttpClient(handler)
        {
            BaseAddress = server,
            Timeout = TimeSpan.FromSeconds(60),
            MaxResponseContentBufferSize = MaxResponseLength,
        };
    }

    public async Task<UploadResult> UploadAsync(StoredCapture capture, CancellationToken cancellationToken)
    {
        if (readToken() is not { } token)
        {
            log("Upload waiting: connect from the tray menu.");

            return new UploadResult(UploadStatus.TryLater, Reason: "not connected");
        }

        byte[] imageBytes;

        try
        {
            imageBytes = await File.ReadAllBytesAsync(capture.ImagePath, cancellationToken).ConfigureAwait(false);
        }
        catch (FileNotFoundException)
        {
            log($"Upload of {capture.Id} rejected: its image is missing.");

            return new UploadResult(UploadStatus.Rejected, Reason: "its image is missing");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/notes") { Content = Form(capture, imageBytes) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var answer = WireAnswer.Parse(body);
        var quota = answer?.Quota?.Validate();

        if (response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK)
        {
            // Only the server's own answer lets the capture be deleted: a page from a proxy or a Wi-Fi
            // sign-in portal can also say 200.
            if (answer?.CaptureId is { } id
                && string.Equals(id, capture.Id.ToString(), StringComparison.OrdinalIgnoreCase))
            {
                log($"Uploaded {capture.Id}: {status}.");

                return new UploadResult(UploadStatus.Confirmed, Quota: quota);
            }

            log($"Upload of {capture.Id}: {status} without the capture's id; will retry.");

            return new UploadResult(UploadStatus.TryLater, Reason: $"{status}, not the server's answer");
        }

        var reason = answer?.Code is { } code ? $"{status} {code}" : $"{status}";

        switch (response.StatusCode)
        {
            case HttpStatusCode.Unauthorized:
                log($"Upload of {capture.Id}: the server refused the device token.");

                return new UploadResult(UploadStatus.Unauthorized, Reason: reason);

            case HttpStatusCode.TooManyRequests:
                log($"Upload of {capture.Id}: {reason}; waiting.");

                return new UploadResult(UploadStatus.RateLimited, WaitFor(response, answer, quota), reason, quota);

            case HttpStatusCode.InsufficientStorage:
                // Which limit was reached: the number of images or the space.
                var full = answer?.Limit is { } limit ? $"{reason}, {limit}" : reason;
                log($"Upload of {capture.Id}: {full}; stopping.");

                return new UploadResult(UploadStatus.TierFull, Reason: full, Quota: quota);

            case HttpStatusCode.InternalServerError:
                log($"Upload of {capture.Id}: {reason}; will retry once.");

                return new UploadResult(UploadStatus.ServerError, Reason: reason);

            case >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError:
                log($"Upload of {capture.Id} rejected: {reason}.");

                return new UploadResult(UploadStatus.Rejected, Reason: reason);

            default:
                log($"Upload of {capture.Id}: {reason}; will retry.");

                return new UploadResult(UploadStatus.TryLater, Reason: reason);
        }
    }

    private static MultipartFormDataContent Form(StoredCapture capture, byte[] imageBytes)
    {
        var form = new MultipartFormDataContent();

        var image = new ByteArrayContent(imageBytes);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/webp");
        Add(form, image, "image", "capture.webp");

        Add(form, new StringContent(capture.Id.ToString()), "capture_id");
        Add(form, new StringContent(capture.Program.ExecutableTitle), "executable_title");

        if (capture.Program.Executable is { } executable)
        {
            Add(form, new StringContent(executable), "executable");
        }

        if (capture.Program.SteamTitle is { } steamTitle)
        {
            Add(form, new StringContent(steamTitle), "steam_title");
        }

        var capturedAt = capture.CapturedAt.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        Add(form, new StringContent(capturedAt), "captured_at");

        return form;
    }

    private static void Add(MultipartFormDataContent form, HttpContent part, string name, string? fileName = null)
    {
        // Set by hand to quote the names, as browsers do.
        part.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data")
        {
            Name = $"\"{name}\"",
            FileName = fileName is null ? null : $"\"{fileName}\"",
        };

        form.Add(part);
    }


    // How long to wait after a 429: the header, else the seconds in the body, else the time at which the
    // quota says the oldest counted upload leaves the window. Null leaves the choice to the queue.
    private static TimeSpan? WaitFor(HttpResponseMessage response, WireAnswer? answer, Quota? quota)
    {
        var header = response.Headers.RetryAfter;
        TimeSpan? wait = header?.Delta ?? header?.Date - DateTimeOffset.UtcNow;

        wait ??= answer?.RetryAfter is >= 0 and var seconds ? TimeSpan.FromSeconds(seconds) : null;
        wait ??= quota?.Uploads.ResetsAt - DateTimeOffset.UtcNow;

        return wait > TimeSpan.Zero ? wait : null;
    }

    /// <summary>What the server's JSON answers to an upload may hold; each part is optional.</summary>
    private sealed record WireAnswer(
        [property: JsonPropertyName("capture_id")] string? CaptureId,
        [property: JsonPropertyName("code")] string? Code,
        [property: JsonPropertyName("limit")] string? Limit,
        [property: JsonPropertyName("retry_after")] double? RetryAfter,
        [property: JsonPropertyName("quota")] JsonElement? RawQuota)
    {
        /// <summary>The quota, or null if the answer has none or it is odd. It never makes the answer unreadable.</summary>
        public WireQuota? Quota
        {
            get
            {
                try
                {
                    return RawQuota?.Deserialize<WireQuota>();
                }
                catch (JsonException)
                {
                    return null;
                }
            }
        }

        /// <summary>The answer, or null if the text is not a JSON object of the expected shape.</summary>
        public static WireAnswer? Parse(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<WireAnswer>(json);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
