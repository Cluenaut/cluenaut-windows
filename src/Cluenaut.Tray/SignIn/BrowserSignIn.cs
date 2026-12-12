using System.Net;
using System.Net.Http;

namespace Cluenaut.Tray.SignIn;

internal enum SignInOutcome
{
    /// <summary>The server issued a token.</summary>
    Signed,

    /// <summary>The user refused on the approval page.</summary>
    Denied,

    /// <summary>Nobody approved within the time allowed.</summary>
    TimedOut,

    /// <summary>The browser could not be opened.</summary>
    BrowserFailed,

    /// <summary>The listener could not be started.</summary>
    ListenerFailed,

    /// <summary>The server refused or failed the exchange: see the error.</summary>
    ExchangeFailed,

    /// <summary>The server issued a token, but it could not be stored.</summary>
    StorageFailed,
}

internal sealed record SignInResult(SignInOutcome Outcome, ExchangeResult? Exchange = null);

/// <summary>
/// Signs in through the browser: authorization code with PKCE, returning to a listener on 127.0.0.1.
/// Never logs the code, the verifier or the token.
/// </summary>
internal static class BrowserSignIn
{
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    /// <param name="openBrowser">Opens the address, and says whether it could.</param>
    public static async Task<SignInResult> RunAsync(
        HttpClient client,
        string deviceName,
        Func<Uri, bool> openBrowser,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        LoopbackListener listener;

        try
        {
            listener = LoopbackListener.Start();
        }
        catch (HttpListenerException)
        {
            return new SignInResult(SignInOutcome.ListenerFailed);
        }

        using (listener)
        {
            var pkce = Pkce.Create();
            var address = AuthorizeAddress(client.BaseAddress!, listener.RedirectUri, pkce, deviceName);

            // Listening first, so that the browser can't come back before the listener is ready.
            var waiting = listener.WaitAsync(pkce.State, timeout, cancellationToken);

            if (!openBrowser(address))
            {
                // Stops the listener, and ends the wait.
                listener.Dispose();
                await Task.WhenAny(waiting).ConfigureAwait(false);

                return new SignInResult(SignInOutcome.BrowserFailed);
            }

            CallbackResult callback;

            try
            {
                callback = await waiting.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return new SignInResult(SignInOutcome.TimedOut);
            }

            if (callback.Kind == CallbackKind.Denied)
            {
                return new SignInResult(SignInOutcome.Denied);
            }

            var exchange = await TokenExchange
                .ExchangeAsync(client, callback.Code!, pkce.Verifier, listener.RedirectUri, cancellationToken)
                .ConfigureAwait(false);

            return new SignInResult(exchange.Succeeded ? SignInOutcome.Signed : SignInOutcome.ExchangeFailed, exchange);
        }
    }

    public static Uri AuthorizeAddress(Uri server, string redirectUri, Pkce pkce, string deviceName)
    {
        var query = string.Join(
            "&",
            new (string Name, string Value)[]
            {
                ("response_type", "code"),
                ("client_id", TokenExchange.ClientId),
                ("redirect_uri", redirectUri),
                ("code_challenge", pkce.Challenge),
                ("code_challenge_method", "S256"),
                ("state", pkce.State),
                ("device_name", deviceName),
            }.Select(pair => $"{pair.Name}={Uri.EscapeDataString(pair.Value)}"));

        return new Uri(server, $"devices/authorize?{query}");
    }
}
