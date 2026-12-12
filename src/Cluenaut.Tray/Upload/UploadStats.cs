namespace Cluenaut.Tray.Upload;

/// <summary>The last capture the server confirmed.</summary>
internal sealed record LastUpload(DateTimeOffset At, string Title, int Bytes);

/// <summary>What the upload queue is doing.</summary>
internal enum QueueState
{
    /// <summary>Nothing for the connected account is waiting.</summary>
    Idle,

    Uploading,

    /// <summary>The last attempt failed and the queue waits to try again.</summary>
    Retrying,

    /// <summary>Waiting for the time the server gave, after a 429.</summary>
    RateLimited,

    /// <summary>Stopped because the quota is full, until a refresh shows room.</summary>
    Full,

    /// <summary>Stopped because the server refused the device token, until the user connects again.</summary>
    Paused,
}

/// <summary>What the upload queue has done since the app started.</summary>
/// <param name="Waiting">The connected account's captures not confirmed yet, including the one being sent.</param>
/// <param name="Failed">The connected account's captures the server refused for good.</param>
/// <param name="Confirmed">Captures the server has.</param>
/// <param name="LastProblem">Why the latest attempt did not go through, or null if it did.</param>
/// <param name="WaitingUntil">When uploads go on, in the state <see cref="QueueState.RateLimited"/>.</param>
/// <param name="Quota">The latest quota the server reported, with its time.</param>
internal sealed record UploadStats(
    int Waiting,
    int Failed,
    int Confirmed,
    LastUpload? LastUpload,
    string? LastProblem,
    QueueState State = QueueState.Idle,
    DateTimeOffset? WaitingUntil = null,
    QuotaReading? Quota = null);
