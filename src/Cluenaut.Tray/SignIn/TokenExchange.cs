using System.Net;
using System.Net.Http;

namespace Cluenaut.Tray.SignIn;

internal enum ExchangeError
{
    /// <summary>The code or verifier is wrong, used or expired. The code can't be tried again.</summary>
    InvalidGrant,

    /// <summary>Another 400, with an OAuth error code: a bug of the app or of the server.</summary>
    InvalidRequest,

    /// <summary>Too many failed attempts from this address.</summary>
    RateLimited,

    /// <summary>The server failed, or answered something other than its contract.</summary>
    ServerError,

    /// <summary>The server could not be reached.</summary>
    Unreachable,
}

/// <param name="Token">A secret, set on success only: never logged.</param>
internal sealed record ExchangeResult(
    string? Token,
    ServerSettings? Settings,
    ExchangeError? Error,
    TimeSpan? RetryAfter = null)
{
    public bool Succeeded => Error is null;
}

/// <summary>Exchanges the code from the browser for a device token, at <c>POST /api/token</c>.</summary>
internal static class TokenExchange
{
    public const string ClientId = "cluenaut-tray";

    public static async Task<ExchangeResult> ExchangeAsync(
        HttpClient client,
        string code,
        string verifier,
        string redirectUri,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = ClientId,
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = redirectUri,
            }),
        };

        try
        {
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            return Interpret(response, body);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            // The messages of these may quote the request's address, never its content, but say nothing.
            return Failure(ExchangeError.Unreachable);
        }
    }

    private static ExchangeResult Interpret(HttpResponseMessage response, string body)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                return ReadSuccess(body) ?? Failure(ExchangeError.ServerError);

            case HttpStatusCode.TooManyRequests:
                var header = response.Headers.RetryAfter;
                var wait = header?.Delta ?? header?.Date - DateTimeOffset.UtcNow;

                return Failure(ExchangeError.RateLimited, wait > TimeSpan.Zero ? wait : null);

            case HttpStatusCode.BadRequest:
                return Failure(
                    ServerAnswer.Parse(body)?.Error == "invalid_grant"
                        ? ExchangeError.InvalidGrant
                        : ExchangeError.InvalidRequest);

            default:
                return Failure(ExchangeError.ServerError);
        }
    }

    private static ExchangeResult? ReadSuccess(string body)
    {
        return ServerAnswer.Parse(body) is { } answer
            && string.Equals(answer.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)
            && DeviceTokenStore.Acceptable(answer.AccessToken) is { } token
            && answer.Settings() is { } settings
                ? new ExchangeResult(token, settings, null)
                : null;
    }

    private static ExchangeResult Failure(ExchangeError error, TimeSpan? retryAfter = null) =>
        new(null, null, error, retryAfter);
}
