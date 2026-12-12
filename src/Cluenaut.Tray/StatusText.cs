using System.Globalization;
using Cluenaut.Capture.Compression;
using Cluenaut.Shared;
using Cluenaut.Tray.SignIn;
using Cluenaut.Tray.Store;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray;

/// <summary>The sentences of the status window. Pure, so that they are tested without a window.</summary>
internal static class StatusText
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>
    /// Whose captures they are, to follow "captures": "of a@example.com", or "taken without an account" for those
    /// taken while no account was known.
    /// </summary>
    public static string Owner(string account) => account.Length == 0 ? "taken without an account" : $"of {account}";

    /// <summary>A count with its noun in the singular or the plural: "1 capture", "3 captures".</summary>
    public static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>What to tell the user when connecting ends.</summary>
    public static string Connect(SignInResult result) => result.Outcome switch
    {
        SignInOutcome.Signed => "Connected. Your captures will upload.",
        SignInOutcome.Denied => "This PC was not connected.",
        SignInOutcome.TimedOut => "Connecting timed out. Choose Connect to try again.",
        SignInOutcome.BrowserFailed => "The browser could not be opened.",
        SignInOutcome.ListenerFailed => "Connecting could not listen for the browser. Check the firewall.",
        SignInOutcome.StorageFailed => "Connected, but the token could not be stored on this PC.",
        _ => result.Exchange?.Error switch
        {
            ExchangeError.InvalidGrant => "The connection request expired or was already used. Choose Connect to try again.",
            ExchangeError.RateLimited => "Too many attempts. Wait a minute, then try again.",
            ExchangeError.Unreachable => "The server could not be reached.",
            _ => "The server refused the connection.",
        },
    };

    public static string Account(bool signedIn, string? email) =>
        !signedIn ? "Not connected" : email is null ? "Connected" : $"Connected as {email}";

    /// <summary>
    /// Whether the server can be reached, from the last check and the last upload: whichever is newer
    /// wins, since a capture that went through proves the connection.
    /// </summary>
    public static string Connection(bool signedIn, ServerContact? contact, LastUpload? lastUpload, DateTimeOffset now)
    {
        if (!signedIn)
        {
            return "Connect this PC to your account";
        }

        if (lastUpload is { } upload && (contact is null || contact.Reached || upload.At > contact.At))
        {
            var at = contact is { Reached: true } && contact.At > upload.At ? contact.At : upload.At;

            return $"Connected, last contact {Time(at, now)}";
        }

        return contact switch
        {
            null => "Not checked yet",
            { Reached: true } => $"Connected, last contact {Time(contact.At, now)}",
            _ => $"Cannot reach the server since {Time(contact.UnreachableSince ?? contact.At, now)}"
                + (contact.Problem is { } why ? $": {why}" : ""),
        };
    }

    /// <summary>
    /// What to tell the user in warning colours when this PC is connected but the server cannot be reached.
    /// </summary>
    public static string? ConnectionWarning(bool signedIn, ServerContact? contact) =>
        signedIn && contact is { Reached: false }
            ? "Connected, but the server cannot be reached: captures wait on this PC until it answers."
            : null;

    public static string Version(string? latest, Version current)
    {
        var text = current.ToString(3);

        if (!System.Version.TryParse(latest, out _))
        {
            return $"Version {text}";
        }

        return UpdateNotice.Newer(latest, current) is { } newer
            ? $"Version {text}, version {newer} is available"
            : $"Version {text}, up to date";
    }

    public static IReadOnlyList<string> Options(UploadOptions options) =>
    [
        $"Largest image: {options.MaxPixels.ToString("N0", Culture)} pixels",
        $"Largest file: {Size(options.MaxFileSize)}",
    ];

    public static IReadOnlyList<string> Uploads(UploadStats stats, DateTimeOffset now)
    {
        var lines = new List<string>
        {
            $"Uploaded: {stats.Confirmed}",
            $"Waiting: {stats.Waiting}",
            $"Failed for good: {stats.Failed}",
            stats.LastUpload is { } last
                ? $"Last upload: {Time(last.At, now)}, \"{last.Title}\", {Size(last.Bytes)}"
                : "Last upload: none yet",
        };

        if (stats.LastProblem is { } problem)
        {
            lines.Add($"Last problem: {problem}");
        }

        return lines;
    }

    /// <summary>
    /// What is left to do after installing: connect this PC, and choose the key that takes a capture. Empty
    /// once both are done.
    /// </summary>
    public static IReadOnlyList<string> Setup(bool signedIn, bool hasHotkey)
    {
        var steps = new List<string>();

        if (!signedIn)
        {
            steps.Add("Connect this PC to your account: choose Connect below.");
        }

        if (!hasHotkey)
        {
            steps.Add("Choose the key that takes a capture, on the Settings page. There is no default.");
        }

        return steps;
    }

    /// <summary>What the upload queue is doing, in a sentence.</summary>
    public static string Queue(UploadStats stats, DateTimeOffset now)
    {
        var waiting = stats.Waiting == 1 ? "1 capture waits" : $"{stats.Waiting} captures wait";

        return stats.State switch
        {
            QueueState.Idle => "Nothing is waiting to upload.",
            QueueState.Uploading => $"Uploading: {waiting}.",
            QueueState.Retrying => $"The last upload did not go through, and the app will try again: {waiting}.",
            QueueState.RateLimited when stats.WaitingUntil is { } until =>
                $"Waiting until {Time(until, now)} because of the upload rate limit: {waiting}.",
            QueueState.RateLimited => $"Waiting because of the upload rate limit: {waiting}.",
            QueueState.Full =>
                $"Stopped because your quota is full: {waiting}. Delete notes or discard drafts in the web app, and they upload.",
            QueueState.Paused => $"Stopped because the server refused this PC: {waiting}. Connect again to go on.",
            _ => "",
        };
    }

    /// <summary>
    /// The problem that the tray icon shows, in a few words, or null if there is none. It stays until the
    /// problem is resolved, since Windows may hold notifications back while a game runs.
    /// </summary>
    public static string? Problem(bool tokenRefused, UploadStats stats) =>
        tokenRefused ? "the server refused this PC: connect again"
        : stats.State == QueueState.Full ? "your quota is full"
        : stats.Failed > 0 ? (stats.Failed == 1 ? "1 upload failed" : $"{stats.Failed} uploads failed")
        : null;

    /// <summary>The account's quota as the server last reported it, and when.</summary>
    public static IReadOnlyList<string> Quota(QuotaReading? reading, DateTimeOffset now) =>
        reading is not { } known
            ? ["Not reported yet"]
            :
            [
                $"Images kept: {known.Quota.Images.Used.ToString("N0", Culture)} of {known.Quota.Images.Limit.ToString("N0", Culture)}",
                $"Space used: {Size(known.Quota.Bytes.Used)} of {Size(known.Quota.Bytes.Limit)}",
                $"Reported {Time(known.At, now)}",
            ];

    /// <summary>The captures folder with how full it is, and the captures that wait for other accounts.</summary>
    /// <param name="usage">What the folder holds, or null if it cannot be read.</param>
    /// <param name="others">
    /// The email of each other account with the captures it has in the folder, and the empty account for the
    /// captures taken with none, which wait for a connection.
    /// </param>
    public static IReadOnlyList<string> Captures(
        string folder,
        StoreUsage? usage,
        int maxCaptures,
        long maxBytes,
        IEnumerable<(string Account, int Count)> others)
    {
        var lines = new List<string> { $"Folder: {folder}" };

        lines.Add(usage is { } used
            ? $"Holds {used.Count} of {maxCaptures} captures, {Megabytes(used.Bytes)} of {Megabytes(maxBytes)}"
            : "The folder is unavailable: captures are refused until it is back.");

        foreach (var (account, count) in others)
        {
            lines.Add(account.Length == 0
                ? $"{Count(count, "capture")} taken without an account, uploading once you connect"
                : $"For {account}: {(count == 1 ? "1 capture waits" : $"{count} captures wait")}, and upload when you connect as them");
        }

        return lines;
    }

    // The server's sizes are binary: its limit of 600 KB is 614,400 bytes.
    private static string Size(long bytes) =>
        bytes < 1024 ? $"{bytes} bytes"
        : bytes < 1024 * 1024 ? $"{(bytes / 1024.0).ToString("0.#", Culture)} KB"
        : $"{(bytes / 1048576.0).ToString("0.#", Culture)} MB";

    // The captures folder's limits are in the user's megabytes of 1,000,000 bytes, as in Settings.
    private static string Megabytes(long bytes) =>
        $"{(bytes / (double)CaptureLimits.BytesPerMegabyte).ToString("0.#", Culture)} MB";


    /// <summary>The time of day, with the date when it is not today.</summary>
    private static string Time(DateTimeOffset at, DateTimeOffset now) =>
        at.Date == now.Date
            ? at.ToString("HH:mm:ss", Culture)
            : at.ToString("d MMM HH:mm", Culture);
}
