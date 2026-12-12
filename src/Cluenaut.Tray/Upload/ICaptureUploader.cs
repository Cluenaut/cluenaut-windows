using Cluenaut.Tray.Store;

namespace Cluenaut.Tray.Upload;

/// <summary>How an attempt to upload a capture ended, which decides what the queue does next.</summary>
internal enum UploadStatus
{
    /// <summary>The server has the capture (201 or 200).</summary>
    Confirmed,

    /// <summary>The server refuses the capture, and would refuse it again (413, 422 and other 4xx).</summary>
    Rejected,

    /// <summary>The upload may succeed later: a network failure or another 5xx. The queue retries with growing delays.</summary>
    TryLater,

    /// <summary>The server failed (500). The queue retries once, and then marks the capture as failed.</summary>
    ServerError,

    /// <summary>Too many uploads (429). The queue waits for the time the server gives.</summary>
    RateLimited,

    /// <summary>The account is full (507). The queue stops until a refresh of the quota shows room.</summary>
    TierFull,

    /// <summary>The server refused the device token (401). The queue pauses until the user connects again.</summary>
    Unauthorized,
}

/// <param name="RetryAfter">How long the server asks to wait before trying again, if it says.</param>
/// <param name="Reason">Why the capture did not go through, for the user to read; never a secret.</param>
/// <param name="Quota">The quota the answer reported, if it did.</param>
internal readonly record struct UploadResult(
    UploadStatus Status,
    TimeSpan? RetryAfter = null,
    string? Reason = null,
    Quota? Quota = null);

internal interface ICaptureUploader
{
    Task<UploadResult> UploadAsync(StoredCapture capture, CancellationToken cancellationToken);
}
