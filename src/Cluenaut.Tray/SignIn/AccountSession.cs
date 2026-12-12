using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using Cluenaut.Capture.Compression;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.SignIn;

/// <summary>
/// Who the tray app is signed in as: the device token, the upload options and the latest version, which
/// the server sends at sign-in and at startup. Never logs the token.
/// </summary>
/// <param name="client">Made by <c>HttpCaptureUploader.CreateClient</c>, except in tests.</param>
/// <param name="savedEmail">Reads the email that was kept the last time the server said it, if any.</param>
/// <param name="saveEmail">Keeps the email, or forgets it when null.</param>
internal sealed class AccountSession(
    HttpClient client,
    DeviceTokenStore tokens,
    Action<string> log,
    Func<string?>? savedEmail = null,
    Action<string?>? saveEmail = null)
{
    // The initial values of the specification, until the server says otherwise.
    private UploadOptions _options = new();
    private ServerContact? _contact;
    private QuotaReading? _quota;
    private bool _refused;

    /// <summary>The quota that the server last reported to a refresh, with its time, or null if it never did.</summary>
    public QuotaReading? Quota => Volatile.Read(ref _quota);

    /// <summary>How to prepare images: the server's, as last received, or the initial ones.</summary>
    public UploadOptions Options => Volatile.Read(ref _options);

    /// <summary>The newest version of the app, as the server last said.</summary>
    public string? LatestVersion { get; private set; }

    /// <summary>
    /// The connected account's email: the server's, or the one kept from before while it has not answered
    /// yet. Null when signed out.
    /// </summary>
    public string? Email
    {
        get => field ??= tokens.IsSignedIn ? savedEmail?.Invoke() : null;
        private set;
    }

    /// <summary>How the last attempt to reach the server went, or null if there was none yet.</summary>
    public ServerContact? Contact => Volatile.Read(ref _contact);

    public bool IsSignedIn => tokens.IsSignedIn;

    /// <summary>The token to send, or null if signed out.</summary>
    public string? Token() => tokens.Read();

    /// <summary>Opens the browser, and stores the token if the user approves.</summary>
    public async Task<SignInResult> SignInAsync(
        string deviceName,
        Func<Uri, bool> openBrowser,
        CancellationToken cancellationToken)
    {
        var result = await BrowserSignIn
            .RunAsync(client, deviceName, openBrowser, BrowserSignIn.Timeout, cancellationToken)
            .ConfigureAwait(false);

        if (result.Outcome == SignInOutcome.Signed)
        {
            try
            {
                tokens.Save(result.Exchange!.Token!);
            }
            catch (IOException e)
            {
                log($"The device token could not be stored: {e.Message}");

                return new SignInResult(SignInOutcome.StorageFailed);
            }

            Apply(result.Exchange!.Settings!);
            Reached(true);
            Volatile.Write(ref _refused, false);
            log("Connected.");

            // The sign-in answer has no email, only GET /api/me does, and without the account a capture is
            // refused. A failure here is no failure of the sign-in: it is noted as no contact.
            await RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
        else if (result.Exchange?.Error is { } error)
        {
            Reached(error != ExchangeError.Unreachable);
        }

        return result;
    }

    /// <summary>Notes that an upload or another call reached the server, or could not.</summary>
    public void Reached(bool reached, string? problem = null)
    {
        var previous = Contact;

        Volatile.Write(
            ref _contact,
            new ServerContact(
                reached,
                DateTimeOffset.Now,
                // Since when the server has been unreachable, or null when it can be reached.
                reached ? null : previous is { Reached: false } ? previous.UnreachableSince : DateTimeOffset.Now,
                reached ? null : problem));
    }

    /// <summary>
    /// Asks the server for the options and version, with the stored token. A refused token (revoked on the
    /// web app, or expired) signs the app out; any other failure keeps what the app has.
    /// </summary>
    /// <returns>False if there is no token, or the token was refused.</returns>
    public async Task<bool> RefreshAsync(CancellationToken cancellationToken)
    {
        if (tokens.Read() is not { } token)
        {
            return false;
        }

        try
        {
            using var request = Authorized(HttpMethod.Get, "api/me", token);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                Refused();

                return false;
            }

            if (response.StatusCode == HttpStatusCode.OK && ServerAnswer.Parse(body)?.Settings() is { } settings)
            {
                Apply(settings);
                Reached(true);

                return true;
            }

            // Anything but a clean answer, such as a 5xx or a page from a Wi-Fi portal, is no contact.
            var problem = response.StatusCode == HttpStatusCode.OK
                ? "the answer was not the server's"
                : $"the server answered {(int)response.StatusCode}";

            Reached(false, problem);
            log($"The account could not be read: {problem}.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException
            && !cancellationToken.IsCancellationRequested)
        {
            var problem = e is TaskCanceledException
                ? "the server did not answer in time"
                : $"the server is unreachable ({e.InnerException?.Message ?? e.Message})";

            Reached(false, problem);
            log($"The account could not be read: {problem}.");
        }

        return true;
    }

    /// <summary>The server refused the token, on a refresh or an upload: remove it, and be signed out.</summary>
    public void Refused()
    {
        Reached(true);
        log("The server refused the device token: disconnected.");
        Forget();
        Volatile.Write(ref _refused, true);
    }

    /// <summary>Whether the server refused the token and the user has not connected since.</summary>
    public bool WasRefused => Volatile.Read(ref _refused);

    /// <summary>Revokes the token at the server and removes it from the PC.</summary>
    /// <returns>
    /// Whether the server revoked it, or already had. When false, the token is removed from the PC all the
    /// same, and the user can revoke it in the web app's settings.
    /// </returns>
    public async Task<bool> SignOutAsync(CancellationToken cancellationToken)
    {
        var revoked = false;

        if (tokens.Read() is { } token)
        {
            try
            {
                using var request = Authorized(HttpMethod.Delete, "api/token", token);
                using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);

                // 401: the token is not valid anyway.
                revoked = response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Unauthorized;

                if (!revoked)
                {
                    log($"The server did not revoke the device token: {(int)response.StatusCode}.");
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException
                && !cancellationToken.IsCancellationRequested)
            {
                log("The device token could not be revoked: the server is unreachable.");
            }
        }
        else
        {
            revoked = true;
        }

        Forget();

        return revoked;
    }

    private void Forget()
    {
        try
        {
            tokens.Delete();
        }
        catch (IOException e)
        {
            log($"The device token could not be removed: {e.Message}");
        }

        Email = null;
        Volatile.Write(ref _quota, null);
        KeepEmail(null);
    }

    private void Apply(ServerSettings settings)
    {
        Volatile.Write(ref _options, settings.UploadOptions);
        LatestVersion = settings.LatestVersion;

        if (settings.Quota is { } quota)
        {
            Volatile.Write(ref _quota, new QuotaReading(quota, DateTimeOffset.Now));
        }

        if (settings.Email is { } email)
        {
            Email = email;
            KeepEmail(email);
        }
    }

    private void KeepEmail(string? email)
    {
        try
        {
            saveEmail?.Invoke(email);
        }
        catch (IOException e)
        {
            log($"The account could not be remembered: {e.Message}");
        }
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string address, string token) =>
        new(method, address) { Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) } };
}
