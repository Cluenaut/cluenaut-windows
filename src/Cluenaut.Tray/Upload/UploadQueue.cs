using System.IO;
using Cluenaut.Tray.Store;

namespace Cluenaut.Tray.Upload;

/// <summary>
/// The captures that the server has not confirmed, oldest first. They live in the captures folder: the queue
/// only orders them, so it can be rebuilt from the folder at any time. Only the connected account's captures
/// upload. What each answer of the server does is in the specification's table of upload results.
/// </summary>
/// <param name="account">The email of the connected account, or null if none or not known yet.</param>
/// <param name="keeper">Deletes a capture the server confirmed, and records which ones failed for good.</param>
/// <param name="delay">Waits between attempts; <c>Task.Delay</c> unless a test replaces it.</param>
internal sealed class UploadQueue(
    Func<string?> account,
    ICaptureKeeper keeper,
    Func<TimeSpan, CancellationToken, Task>? delay = null) : IDisposable
{
    /// <summary>The wait after a first failed attempt. It doubles after each further one.</summary>
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(5);

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Lock _lock = new();
    private readonly List<StoredCapture> _waiting = [];
    private readonly List<StoredCapture> _failed = [];

    // Every capture the queue has taken since the app started, so that listing the folder again, which may
    // still show one that was just uploaded, never queues it twice.
    private readonly HashSet<Guid> _known = [];
    private readonly SemaphoreSlim _wake = new(0);

    private int _confirmed;
    private LastUpload? _lastUpload;
    private string? _lastProblem;
    private bool _uploading;
    private bool _paused;
    private bool _full;
    private DateTimeOffset? _rateLimitedUntil;
    private QuotaReading? _quota;

    /// <summary>
    /// Raised when the server refuses the device token. The queue has paused; the handler disconnects the app,
    /// and <see cref="Resume"/> goes on once the user connects again.
    /// </summary>
    public event Action? TokenRefused;

    /// <summary>Raised when the server refuses a capture for good, with the reason. The capture stays in the folder.</summary>
    public event Action<StoredCapture, string>? CaptureFailed;

    /// <summary>Raised once when the queue stops because the quota is full.</summary>
    public event Action? QuotaFull;

    /// <summary>The counts since the app started, and what went wrong last. Never keeps a capture's content.</summary>
    public UploadStats Stats
    {
        get
        {
            lock (_lock)
            {
                var waiting = _waiting.Count(IsForConnectedAccount);
                var state = _paused ? QueueState.Paused
                    : _full ? QueueState.Full
                    : _rateLimitedUntil is not null ? QueueState.RateLimited
                    : waiting == 0 ? QueueState.Idle
                    : _uploading || _lastProblem is null ? QueueState.Uploading
                    : QueueState.Retrying;

                return new UploadStats(
                    waiting,
                    _failed.Count(IsForConnectedAccount),
                    _confirmed,
                    _lastUpload,
                    _lastProblem,
                    state,
                    state == QueueState.RateLimited ? _rateLimitedUntil : null,
                    _quota);
            }
        }
    }

    /// <summary>The connected account's captures that are not confirmed, including the one being sent.</summary>
    public int WaitingCount => Stats.Waiting;

    /// <summary>The connected account's captures that failed for good.</summary>
    public int FailedCount => Stats.Failed;

    /// <summary>Whether the queue has met a capture, so that listing the folder need not read it again.</summary>
    public bool IsKnown(Guid id)
    {
        lock (_lock)
        {
            return _known.Contains(id);
        }
    }

    /// <summary>Queues a capture, unless the queue has it already. One that failed before stays failed.</summary>
    public void Add(StoredCapture capture)
    {
        lock (_lock)
        {
            if (!_known.Add(capture.Id))
            {
                return;
            }

            if (capture.FailedReason is not null)
            {
                _failed.Add(capture);

                return;
            }

            InsertWaiting(capture);
        }

        Wake();
    }

    /// <summary>
    /// Forgets every capture, because the captures folder changed. List the new folder and add what it holds.
    /// An upload in progress finishes, and its capture is deleted from where it was.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _waiting.Clear();
            _failed.Clear();
            _known.Clear();
        }

        Wake();
    }

    /// <summary>Tells the queue that the connected account changed, so it looks for a capture to send.</summary>
    public void Wake() => _wake.Release();

    /// <summary>
    /// Goes on after the user connected again: the pause for a refused token ends, and the quota of the
    /// previous account is forgotten.
    /// </summary>
    public void Resume()
    {
        lock (_lock)
        {
            _paused = false;
            _full = false;
            _quota = null;
        }

        Wake();
    }

    /// <summary>
    /// Notes a quota that a refresh brought. If the queue stopped because the quota was full and the oldest
    /// waiting capture now fits, it goes on.
    /// </summary>
    public void NoteQuota(QuotaReading reading)
    {
        bool resumed;

        lock (_lock)
        {
            resumed = NoteQuotaLocked(reading);
        }

        if (resumed)
        {
            Wake();
        }
    }

    /// <summary>How many captures the queue holds for each account, waiting and failed together, by email.</summary>
    public IReadOnlyList<(string Account, int Count)> CountsByAccount()
    {
        lock (_lock)
        {
            return
            [
                .. _waiting.Concat(_failed)
                    .GroupBy(c => c.Account, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(g => (g.Key, g.Count())),
            ];
        }
    }

    /// <summary>Deletes every capture of an account, waiting or failed. Call it only when the user asked.</summary>
    /// <returns>How many were deleted.</returns>
    public int DeleteAccount(string email)
    {
        var count = 0;

        lock (_lock)
        {
            var captures = _waiting.Concat(_failed)
                .Where(c => string.Equals(c.Account, email, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            foreach (var capture in captures)
            {
                try
                {
                    keeper.Delete(capture);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"A capture could not be deleted: {e.Message}");

                    continue;
                }

                _waiting.Remove(capture);
                _failed.Remove(capture);
                count++;
            }
        }

        return count;
    }

    /// <summary>Sends the connected account's failed captures again.</summary>
    /// <returns>How many went back into the queue.</returns>
    public int RetryFailed()
    {
        var count = 0;

        lock (_lock)
        {
            foreach (var capture in _failed.Where(IsForConnectedAccount).ToArray())
            {
                StoredCapture cleared;

                try
                {
                    cleared = keeper.ClearFailed(capture);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Still marked in the folder: it is queued now, and a restart would list it as failed again.
                    Console.Error.WriteLine($"A failed capture could not be marked for retry: {e.Message}");
                    cleared = capture with { FailedReason = null };
                }

                _failed.Remove(capture);
                InsertWaiting(cleared);
                count++;
            }
        }

        if (count > 0)
        {
            Wake();
        }

        return count;
    }

    /// <summary>Deletes the connected account's failed captures. Call it only when the user asked.</summary>
    /// <returns>How many were deleted.</returns>
    public int DeleteFailed()
    {
        var count = 0;

        lock (_lock)
        {
            foreach (var capture in _failed.Where(IsForConnectedAccount).ToArray())
            {
                try
                {
                    keeper.Delete(capture);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"A failed capture could not be deleted: {e.Message}");

                    continue;
                }

                _failed.Remove(capture);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Uploads the captures as they come, one at a time, until cancelled. A capture stays in the queue
    /// until the server confirms or refuses it. Run it only once.
    /// </summary>
    public async Task RunAsync(ICaptureUploader uploader, CancellationToken cancellationToken)
    {
        while (true)
        {
            StoredCapture? capture = null;

            lock (_lock)
            {
                if (!_paused && !_full)
                {
                    capture = _waiting.FirstOrDefault(IsForConnectedAccount);
                }
            }

            if (capture is null)
            {
                await _wake.WaitAsync(cancellationToken).ConfigureAwait(false);

                continue;
            }

            var outcome = await UploadUntilSettledAsync(uploader, capture, cancellationToken).ConfigureAwait(false);

            // The capture stays where it is: the account changed, the token was refused or the quota is full.
            if (outcome is not var (status, reason))
            {
                continue;
            }

            if (status == UploadStatus.Confirmed)
            {
                lock (_lock)
                {
                    _waiting.Remove(capture);
                    _confirmed++;
                    _lastUpload = new LastUpload(DateTimeOffset.Now, capture.Program.ExecutableTitle, (int)capture.Size);
                    _lastProblem = null;
                }

                Delete(capture);
            }
            else
            {
                var failed = MarkFailed(capture, reason ?? "failed");

                lock (_lock)
                {
                    _waiting.Remove(capture);
                    _failed.Add(failed);
                }

                CaptureFailed?.Invoke(failed, failed.FailedReason ?? "failed");
            }
        }
    }

    public void Dispose() => _wake.Dispose();

    // The caller holds the lock. Oldest first, also for captures found in the folder after newer ones were taken.
    private void InsertWaiting(StoredCapture capture)
    {
        var index = _waiting.FindIndex(c => c.CapturedAt > capture.CapturedAt);
        _waiting.Insert(index < 0 ? _waiting.Count : index, capture);
    }

    // The caller holds the lock.
    private bool NoteQuotaLocked(QuotaReading reading)
    {
        if (_quota is { } current && current.At > reading.At)
        {
            return false;
        }

        _quota = reading;

        if (!_full)
        {
            return false;
        }

        var oldest = _waiting.FirstOrDefault(IsForConnectedAccount);

        if (oldest is not null && !reading.Quota.Allows(oldest.Size))
        {
            return false;
        }

        _full = false;

        return true;
    }

    // A capture taken with no account known belongs to the next account that connects.
    private bool IsForConnectedAccount(StoredCapture capture) =>
        account() is { } email
        && (!capture.HasAccount || string.Equals(email, capture.Account, StringComparison.OrdinalIgnoreCase));

    private void Delete(StoredCapture capture)
    {
        try
        {
            keeper.Delete(capture);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The server has it. The capture stays in the folder, and a later upload of it is answered with a 200.
            Console.Error.WriteLine($"A confirmed capture could not be deleted: {e.Message}");
        }
    }

    private StoredCapture MarkFailed(StoredCapture capture, string reason)
    {
        try
        {
            return keeper.MarkFailed(capture, reason);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Failed until the app stops: the folder does not say so, and a restart tries it again.
            Console.Error.WriteLine($"A failed capture could not be marked: {e.Message}");

            return capture with { FailedReason = reason };
        }
    }

    /// <returns>How it ended, or null if the capture stays in the queue and the loop must look again.</returns>
    private async Task<(UploadStatus Status, string? Reason)?> UploadUntilSettledAsync(
        ICaptureUploader uploader,
        StoredCapture capture,
        CancellationToken cancellationToken)
    {
        var wait = FirstDelay;
        var serverErrors = 0;

        while (true)
        {
            // The token that signs in is read at each attempt: it must belong to the capture's account.
            if (!IsForConnectedAccount(capture))
            {
                return null;
            }

            lock (_lock)
            {
                _uploading = true;
            }

            UploadResult result;

            try
            {
                result = await TryUploadAsync(uploader, capture, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                lock (_lock)
                {
                    _uploading = false;
                }
            }

            lock (_lock)
            {
                _lastProblem = result.Status == UploadStatus.Confirmed ? null : result.Reason ?? "unknown";

                if (result.Quota is { } quota)
                {
                    NoteQuotaLocked(new QuotaReading(quota, DateTimeOffset.Now));
                }
            }

            switch (result.Status)
            {
                case UploadStatus.Confirmed:
                case UploadStatus.Rejected:
                    return (result.Status, result.Reason);

                case UploadStatus.Unauthorized:
                    lock (_lock)
                    {
                        _paused = true;
                    }

                    TokenRefused?.Invoke();

                    return null;

                case UploadStatus.TierFull:
                    bool wasFull;

                    lock (_lock)
                    {
                        wasFull = _full;
                        _full = true;
                    }

                    if (!wasFull)
                    {
                        QuotaFull?.Invoke();
                    }

                    return null;

                case UploadStatus.ServerError:
                    // Once more, then the capture is given up as failed.
                    if (++serverErrors >= 2)
                    {
                        return (UploadStatus.Rejected, result.Reason);
                    }

                    await _delay(FirstDelay, cancellationToken).ConfigureAwait(false);
                    break;

                case UploadStatus.RateLimited:
                    // Until the time the server gives; captures keep being taken meanwhile.
                    var until = result.RetryAfter ?? wait;

                    lock (_lock)
                    {
                        _rateLimitedUntil = DateTimeOffset.Now + until;
                    }

                    await _delay(until, cancellationToken).ConfigureAwait(false);

                    lock (_lock)
                    {
                        _rateLimitedUntil = null;
                    }

                    if (result.RetryAfter is null)
                    {
                        wait = Grow(wait);
                    }

                    break;

                default:
                    // The others would meet the same problem, so the whole queue waits.
                    await _delay(result.RetryAfter ?? wait, cancellationToken).ConfigureAwait(false);
                    wait = Grow(wait);
                    break;
            }
        }
    }

    private static TimeSpan Grow(TimeSpan wait) => TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, LongestDelay.Ticks));

    private static async Task<UploadResult> TryUploadAsync(
        ICaptureUploader uploader,
        StoredCapture capture,
        CancellationToken cancellationToken)
    {
        try
        {
            return await uploader.UploadAsync(capture, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (!cancellationToken.IsCancellationRequested)
        {
            // A network failure or a timeout must not lose the capture or stop the queue.
            Console.Error.WriteLine($"Upload failed: {e.Message}");

            return new UploadResult(UploadStatus.TryLater, Reason: "the server could not be reached");
        }
    }
}
