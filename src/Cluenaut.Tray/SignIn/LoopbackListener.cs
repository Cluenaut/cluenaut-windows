using System.Net;
using System.Text;
using System.Web;

namespace Cluenaut.Tray.SignIn;

/// <summary>
/// The temporary listener on <c>127.0.0.1</c> where the browser returns after the approval page. It
/// answers one sign-in, then is disposed. Only this PC can reach it, and the request must carry the
/// sign-in's <c>state</c>.
/// </summary>
internal sealed class LoopbackListener : IDisposable
{
    private const string CallbackPath = "/callback";

    private readonly HttpListener _listener = new();

    private LoopbackListener(int port)
    {
        Port = port;
    }

    public int Port { get; }

    /// <summary>The address to give the server as <c>redirect_uri</c>.</summary>
    public string RedirectUri => $"http://127.0.0.1:{Port}{CallbackPath}";

    /// <summary>Starts listening on a free port from 49152, the dynamic range, which is above the 1024 the server requires.</summary>
    /// <exception cref="HttpListenerException">No port could be used.</exception>
    public static LoopbackListener Start()
    {
        HttpListenerException? last = null;

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var listener = new LoopbackListener(Random.Shared.Next(49152, 65536));
            listener._listener.Prefixes.Add($"http://127.0.0.1:{listener.Port}/");

            try
            {
                listener._listener.Start();

                return listener;
            }
            catch (HttpListenerException e)
            {
                // Taken by another program: try another.
                last = e;
                listener.Dispose();
            }
        }

        throw last!;
    }

    /// <summary>
    /// Waits for the browser's answer to the sign-in with this <paramref name="state"/>. Other requests,
    /// and requests with another state, are answered with an error and ignored.
    /// </summary>
    /// <exception cref="OperationCanceledException">Cancelled, or nobody came back in time.</exception>
    public async Task<CallbackResult> WaitAsync(string state, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);

        // GetContextAsync takes no token: stopping the listener ends it.
        using var stop = limit.Token.Register(() =>
        {
            try
            {
                _listener.Stop();
            }
            catch (ObjectDisposedException)
            {
                // Closed already.
            }
        });

        while (true)
        {
            HttpListenerContext context;

            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                limit.Token.ThrowIfCancellationRequested();

                throw;
            }

            var result = Answer(context, state);

            if (result.Kind != CallbackKind.Invalid)
            {
                return result;
            }
        }
    }

    public void Dispose() => _listener.Close();

    private static CallbackResult Answer(HttpListenerContext context, string state)
    {
        var request = context.Request;
        var invalid = new CallbackResult(CallbackKind.Invalid);

        if (request.HttpMethod != "GET" || request.Url?.AbsolutePath != CallbackPath)
        {
            Respond(context, 404, ResultTone.Bad, "Not found", "Nothing is here.");

            return invalid;
        }

        var result = CallbackResult.Read(HttpUtility.ParseQueryString(request.Url.Query), state);

        switch (result.Kind)
        {
            case CallbackKind.Code:
                Respond(context, 200, ResultTone.Good, "Connected", "You can close this tab and go back to the game.");
                break;
            case CallbackKind.Denied:
                Respond(context, 200, ResultTone.Neutral, "Not connected", "This PC was not connected to your account. You can close this tab.");
                break;
            default:
                Respond(
                    context,
                    400,
                    ResultTone.Bad,
                    "That did not work",
                    "This is not the answer to the connection in progress. Go back to Cluenaut and choose Connect again.");
                break;
        }

        return result;
    }

    private static void Respond(HttpListenerContext context, int status, ResultTone tone, string title, string message)
    {
        var body = Encoding.UTF8.GetBytes(
            ResultPage.Html(tone, title, message));

        try
        {
            var response = context.Response;
            response.StatusCode = status;
            response.ContentType = "text/html; charset=utf-8";
            // The page loads nothing from outside, and the address, with its code, must not travel in a Referer.
            response.Headers["Content-Security-Policy"] = ResultPage.ContentSecurityPolicy;
            response.Headers["Referrer-Policy"] = "no-referrer";
            response.ContentLength64 = body.Length;
            response.OutputStream.Write(body);
            response.Close();
        }
        catch (HttpListenerException)
        {
            // The browser went away: the answer is already ours.
        }
    }
}
