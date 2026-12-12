using Cluenaut.Tray.Store;
using Cluenaut.Capture.Programs;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.Tests;

public sealed class UploadQueueTests
{
    private static readonly UploadResult Confirmed = new(UploadStatus.Confirmed);
    private static readonly UploadResult Rejected = new(UploadStatus.Rejected);
    private static readonly UploadResult TryLater = new(UploadStatus.TryLater);

    private readonly List<TimeSpan> _waits = [];

    [Fact]
    public void KeepsCapturesUntilSomethingUploadsThem()
    {
        using var queue = NewQueue();

        queue.Add(Capture());
        queue.Add(Capture());

        Assert.Equal((2, 0), (queue.WaitingCount, queue.FailedCount));
    }

    [Fact]
    public async Task UploadsTheOldestFirstAndRemovesWhatTheServerConfirms()
    {
        using var queue = NewQueue();
        var first = Capture();
        var second = Capture();
        queue.Add(first);
        queue.Add(second);

        var uploaded = await RunAsync(queue, Confirmed, Confirmed);

        Assert.Equal([first, second], uploaded);
        Assert.Equal((0, 0), (queue.WaitingCount, queue.FailedCount));
        Assert.Empty(_waits);
    }

    [Fact]
    public async Task SetsARejectedCaptureAsideAndGoesOn()
    {
        using var queue = NewQueue();
        var first = Capture();
        var second = Capture();
        queue.Add(first);
        queue.Add(second);

        var uploaded = await RunAsync(queue, Rejected, Confirmed);

        Assert.Equal([first, second], uploaded);
        Assert.Equal((0, 1), (queue.WaitingCount, queue.FailedCount));
    }

    [Fact]
    public async Task RetriesTheSameCaptureWithGrowingDelaysUpToTheLongest()
    {
        using var queue = NewQueue();
        var capture = Capture();
        queue.Add(capture);

        var uploaded = await RunAsync(queue, [.. Enumerable.Repeat(TryLater, 9), Confirmed]);

        Assert.All(uploaded, actual => Assert.Same(capture, actual));
        Assert.Equal(
            [5, 10, 20, 40, 80, 160, 300, 300, 300],
            _waits.Select(wait => (int)wait.TotalSeconds));
        Assert.Equal(0, queue.WaitingCount);
    }

    [Fact]
    public async Task StartsAgainFromTheFirstDelayForTheNextCapture()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        queue.Add(Capture());

        await RunAsync(queue, TryLater, TryLater, Confirmed, TryLater, Confirmed);

        Assert.Equal([5, 10, 5], _waits.Select(wait => (int)wait.TotalSeconds));
    }

    [Fact]
    public async Task WaitsAsLongAsTheServerAsks()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        await RunAsync(queue, new UploadResult(UploadStatus.TryLater, TimeSpan.FromMinutes(30)), Confirmed);

        Assert.Equal([TimeSpan.FromMinutes(30)], _waits);
    }

    [Fact]
    public async Task KeepsACaptureWhoseUploadThrows()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        // A null result makes the uploader throw, as a network failure would.
        var uploaded = await RunAsync(queue, null, Confirmed);

        Assert.Equal(2, uploaded.Count);
        Assert.Single(_waits);
        Assert.Equal((0, 0), (queue.WaitingCount, queue.FailedCount));
    }

    [Fact]
    public async Task KeepsTheCaptureWhenCancelled()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        using var cancellation = new CancellationTokenSource();
        var uploader = new ScriptedUploader([TryLater], cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => queue.RunAsync(uploader, cancellation.Token));

        Assert.Equal(1, queue.WaitingCount);
    }

    [Fact]
    public async Task CountsWhatTheServerConfirmsAndNotesTheLastUpload()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        queue.Add(Capture());

        await RunAsync(queue, Confirmed, Confirmed);

        var stats = queue.Stats;
        Assert.Equal((0, 0, 2), (stats.Waiting, stats.Failed, stats.Confirmed));
        Assert.Equal("Game", stats.LastUpload!.Title);
        Assert.Null(stats.LastProblem);
    }

    [Fact]
    public async Task CountsARejectedCaptureWithItsReason()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        await RunAsync(queue, new UploadResult(UploadStatus.Rejected, Reason: "422 invalid_request"));

        var stats = queue.Stats;
        Assert.Equal((0, 1, 0), (stats.Waiting, stats.Failed, stats.Confirmed));
        Assert.Null(stats.LastUpload);
        Assert.Equal("422 invalid_request", stats.LastProblem);
    }

    [Fact]
    public async Task ClearsTheProblemOnceACaptureUploads()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        await RunAsync(queue, new UploadResult(UploadStatus.TryLater, Reason: "503"), Confirmed);

        Assert.Null(queue.Stats.LastProblem);
        Assert.Equal(1, queue.Stats.Confirmed);
    }

    [Theory]
    [InlineData("503", "503")]
    [InlineData(null, "unknown")]
    public async Task KeepsTheProblemWhileTheCaptureWaits(string? reason, string expected)
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        using var cancellation = new CancellationTokenSource();
        var uploader = new ScriptedUploader([new UploadResult(UploadStatus.TryLater, Reason: reason)], cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.RunAsync(uploader, cancellation.Token));

        Assert.Equal(expected, queue.Stats.LastProblem);
        Assert.Equal(1, queue.Stats.Waiting);
    }

    [Fact]
    public async Task NamesANetworkFailureAsAProblem()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        using var cancellation = new CancellationTokenSource();
        var uploader = new ScriptedUploader([null], cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.RunAsync(uploader, cancellation.Token));

        Assert.Equal("the server could not be reached", queue.Stats.LastProblem);
    }

    [Fact]
    public async Task DeletesACaptureOnlyWhenTheServerConfirmsIt()
    {
        using var queue = NewQueue();
        var confirmed = Capture();
        var rejected = Capture();
        queue.Add(confirmed);
        queue.Add(rejected);

        await RunAsync(queue, Confirmed, Rejected);

        Assert.Equal([confirmed], _keeper.Deleted);
    }

    [Fact]
    public async Task KeepsACaptureWhoseDeletionFails()
    {
        _keeper.DeleteFails = true;
        using var queue = NewQueue();
        queue.Add(Capture());

        await RunAsync(queue, Confirmed);

        Assert.Equal(1, queue.Stats.Confirmed);
    }

    [Fact]
    public async Task UploadsOnlyTheConnectedAccountsCaptures()
    {
        using var queue = NewQueue();
        var other = Capture("b@example.com");
        var mine = Capture();
        queue.Add(other);
        queue.Add(mine);

        var uploaded = await RunAsync(queue, Confirmed);

        Assert.Equal([mine], uploaded);
        Assert.Equal((0, 0), (queue.WaitingCount, queue.FailedCount));
        Assert.DoesNotContain(other, _keeper.Deleted);
    }

    [Fact]
    public async Task ComparesTheAccountWithoutRegardToCase()
    {
        using var queue = NewQueue();
        queue.Add(Capture("A@Example.com"));

        var uploaded = await RunAsync(queue, Confirmed);

        Assert.Single(uploaded);
    }

    [Fact]
    public void SendsNothingWhileNoAccountIsKnown()
    {
        _account = null;
        using var queue = NewQueue();

        queue.Add(Capture());

        Assert.Equal(0, queue.WaitingCount);
    }

    [Fact]
    public async Task UploadsACaptureOfAnotherAccountOnceItIsConnected()
    {
        using var queue = NewQueue();
        var other = Capture("b@example.com");
        queue.Add(other);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader([Confirmed], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        _account = "b@example.com";
        queue.Wake();
        await uploader.Finished.Task.WaitAsync(cancellation.Token);

        Assert.Equal([other], uploader.Uploaded);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task DoesNotRetryUnderAnotherAccount()
    {
        using var queue = NewQueue();
        var capture = Capture();
        queue.Add(capture);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var attempts = 0;
        var uploader = new ScriptedUploader([TryLater, TryLater], cancellation)
        {
            // The user connects as someone else while the capture waits to be retried.
            AfterAttempt = () => { if (++attempts == 1) { _account = "b@example.com"; } },
        };

        var run = queue.RunAsync(uploader, cancellation.Token);

        while (_waits.Count == 0)
        {
            await Task.Yield();
        }

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        Assert.Single(uploader.Uploaded);
        Assert.Empty(_keeper.Deleted);
    }

    [Fact]
    public void ForgetsEveryCaptureWhenTheFolderChangesAndTakesTheSameOnesAgain()
    {
        using var queue = NewQueue();
        var waiting = Capture();
        queue.Add(waiting);
        queue.Add(Capture() with { FailedReason = "422" });

        queue.Reset();

        Assert.Equal((0, 0), (queue.WaitingCount, queue.FailedCount));
        Assert.Empty(_keeper.Deleted);

        // The moved captures have the same ids in the new folder.
        queue.Add(waiting);

        Assert.Equal(1, queue.WaitingCount);
    }

    [Fact]
    public void CountsTheCapturesOfEachAccountWaitingAndFailed()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        queue.Add(Capture());
        queue.Add(Capture("B@Example.com"));
        queue.Add(Capture("b@example.com") with { FailedReason = "422" });

        Assert.Equal([("a@example.com", 2), ("B@Example.com", 2)], queue.CountsByAccount());
    }

    [Fact]
    public void DeletesEveryCaptureOfAnAccountAndNoOthers()
    {
        using var queue = NewQueue();
        var mine = Capture();
        var other = Capture("b@example.com");
        var otherFailed = Capture("B@example.com") with { FailedReason = "422" };
        queue.Add(mine);
        queue.Add(other);
        queue.Add(otherFailed);

        var deleted = queue.DeleteAccount("b@example.com");

        Assert.Equal(2, deleted);
        Assert.Equal([other, otherFailed], _keeper.Deleted);
        Assert.Equal([("a@example.com", 1)], queue.CountsByAccount());
    }

    [Fact]
    public async Task SaysItIsRetryingWhileAFailedCaptureWaits()
    {
        using var queue = new UploadQueue(() => _account, _keeper, (_, token) => Task.Delay(Timeout.Infinite, token));
        queue.Add(Capture());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader([TryLater], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        while (queue.Stats.State != QueueState.Retrying)
        {
            await Task.Yield();
        }

        Assert.Equal(1, queue.WaitingCount);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task RaisesAnEventWhenTheServerRefusesACaptureForGood()
    {
        using var queue = NewQueue();
        var capture = Capture();
        queue.Add(capture);
        var events = new List<(StoredCapture Capture, string Reason)>();
        queue.CaptureFailed += (failed, reason) => events.Add((failed, reason));

        await RunAsync(queue, new UploadResult(UploadStatus.Rejected, Reason: "422 invalid_request"));

        var (reported, why) = Assert.Single(events);
        Assert.Equal(capture.Id, reported.Id);
        Assert.Equal("422 invalid_request", why);
    }

    [Fact]
    public async Task RaisesNoEventForACaptureThatUploads()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        var raised = 0;
        queue.CaptureFailed += (_, _) => raised++;
        queue.QuotaFull += () => raised++;

        await RunAsync(queue, Confirmed);

        Assert.Equal(0, raised);
    }

    [Fact]
    public async Task RaisesTheFullQuotaEventEachTimeTheQueueStops()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        var raised = 0;
        queue.QuotaFull += () => raised++;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader([new UploadResult(UploadStatus.TierFull, Quota: FullQuota), Confirmed, new UploadResult(UploadStatus.TierFull, Quota: FullQuota)], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        while (queue.Stats.State != QueueState.Full)
        {
            await Task.Yield();
        }

        // Room again, and then full again: that is a second time it stops, and it says so.
        queue.NoteQuota(new QuotaReading(RoomyQuota, DateTimeOffset.Now));
        queue.Add(Capture());
        await uploader.Finished.Task.WaitAsync(cancellation.Token);

        while (queue.Stats.State != QueueState.Full)
        {
            await Task.Yield();
        }

        Assert.Equal(2, raised);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public void QueuesACaptureOnlyOnce()
    {
        using var queue = NewQueue();
        var capture = Capture();

        queue.Add(capture);
        queue.Add(capture);

        Assert.Equal(1, queue.WaitingCount);
    }

    [Fact]
    public void KnowsTheCapturesItWasGivenUntilItIsReset()
    {
        using var queue = NewQueue();
        var capture = Capture();

        Assert.False(queue.IsKnown(capture.Id));

        queue.Add(capture);

        Assert.True(queue.IsKnown(capture.Id));

        queue.Reset();

        Assert.False(queue.IsKnown(capture.Id));
    }

    [Fact]
    public async Task UploadsTheOldestFirstWhateverTheOrderOfAdding()
    {
        using var queue = NewQueue();
        var older = Capture();
        var newer = Capture();
        queue.Add(newer);
        queue.Add(older);

        var uploaded = await RunAsync(queue, Confirmed, Confirmed);

        Assert.Equal([older, newer], uploaded);
    }

    [Fact]
    public async Task MarksARejectedCaptureAsFailedInTheFolderAndKeepsIt()
    {
        using var queue = NewQueue();
        var capture = Capture();
        queue.Add(capture);

        await RunAsync(queue, new UploadResult(UploadStatus.Rejected, Reason: "422 invalid_request"));

        Assert.Equal("422 invalid_request", Assert.Single(_keeper.Failed).Value);
        Assert.Empty(_keeper.Deleted);
    }

    [Fact]
    public void KeepsACaptureThatFailedBeforeAsFailedAfterARestart()
    {
        using var queue = NewQueue();

        queue.Add(Capture() with { FailedReason = "422 invalid_request" });

        Assert.Equal((0, 1), (queue.WaitingCount, queue.FailedCount));
    }

    [Fact]
    public async Task RetriesFailedCapturesOfTheConnectedAccountOnly()
    {
        using var queue = NewQueue();
        var mine = Capture() with { FailedReason = "422" };
        var other = Capture("b@example.com") with { FailedReason = "422" };
        queue.Add(mine);
        queue.Add(other);

        var retried = queue.RetryFailed();
        var uploaded = await RunAsync(queue, Confirmed);

        Assert.Equal(1, retried);
        Assert.Equal([mine with { FailedReason = null }], uploaded);
        Assert.Equal([mine.Id], _keeper.Cleared);
        Assert.Equal((0, 0), (queue.WaitingCount, queue.FailedCount));
    }

    [Fact]
    public void DeletesFailedCapturesOfTheConnectedAccountOnly()
    {
        using var queue = NewQueue();
        var mine = Capture() with { FailedReason = "422" };
        var other = Capture("b@example.com") with { FailedReason = "422" };
        var waiting = Capture();
        queue.Add(mine);
        queue.Add(other);
        queue.Add(waiting);

        var deleted = queue.DeleteFailed();

        Assert.Equal(1, deleted);
        Assert.Equal([mine], _keeper.Deleted);
        Assert.Equal(1, queue.WaitingCount);
    }

    [Fact]
    public async Task RetriesAServerErrorOnceAndThenFailsTheCapture()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        var error = new UploadResult(UploadStatus.ServerError, Reason: "500 server_error");

        var uploaded = await RunAsync(queue, error, error);

        Assert.Equal(2, uploaded.Count);
        Assert.Equal([UploadQueue.FirstDelay], _waits);
        Assert.Equal((0, 1), (queue.WaitingCount, queue.FailedCount));
        Assert.Equal("500 server_error", Assert.Single(_keeper.Failed).Value);
    }

    [Fact]
    public async Task ConfirmsACaptureWhoseRetryAfterAServerErrorWorks()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        await RunAsync(queue, new UploadResult(UploadStatus.ServerError, Reason: "500"), Confirmed);

        Assert.Equal((0, 0), (queue.WaitingCount, queue.FailedCount));
        Assert.Equal(1, queue.Stats.Confirmed);
    }

    [Fact]
    public async Task WaitsForTheTimeTheServerGivesAfterARateLimitAndKeepsTheCapture()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        var uploaded = await RunAsync(
            queue,
            new UploadResult(UploadStatus.RateLimited, TimeSpan.FromMinutes(20), "429 rate_limited"),
            Confirmed);

        Assert.Equal(2, uploaded.Count);
        Assert.Equal([TimeSpan.FromMinutes(20)], _waits);
        Assert.Equal(0, queue.FailedCount);
        Assert.Equal(QueueState.Idle, queue.Stats.State);
    }

    [Fact]
    public async Task ShowsTheRateLimitWhileItWaits()
    {
        using var queue = new UploadQueue(() => _account, _keeper, (_, token) => Task.Delay(Timeout.Infinite, token));
        queue.Add(Capture());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader(
            [new UploadResult(UploadStatus.RateLimited, TimeSpan.FromMinutes(20))],
            cancellation);

        var run = queue.RunAsync(uploader, cancellation.Token);

        while (queue.Stats.State != QueueState.RateLimited)
        {
            await Task.Yield();
        }

        var stats = queue.Stats;
        Assert.InRange(stats.WaitingUntil!.Value - DateTimeOffset.Now, TimeSpan.FromMinutes(19), TimeSpan.FromMinutes(20));
        Assert.Equal(1, stats.Waiting);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task StopsWhenTheQuotaIsFullAndGoesOnWhenARefreshShowsRoom()
    {
        using var queue = NewQueue();
        var first = Capture();
        var second = Capture();
        queue.Add(first);
        queue.Add(second);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader(
            [new UploadResult(UploadStatus.TierFull, Reason: "507 tier_full, images", Quota: FullQuota), Confirmed, Confirmed],
            cancellation);

        var run = queue.RunAsync(uploader, cancellation.Token);

        while (queue.Stats.State != QueueState.Full)
        {
            await Task.Yield();
        }

        // The queue stays stopped: nothing else is sent, and nothing is lost.
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Single(uploader.Uploaded);
        Assert.Equal(2, queue.WaitingCount);
        Assert.Equal(FullQuota, queue.Stats.Quota!.Quota);

        // A refresh that still shows no room changes nothing.
        queue.NoteQuota(new QuotaReading(FullQuota, DateTimeOffset.Now));
        Assert.Equal(QueueState.Full, queue.Stats.State);

        queue.NoteQuota(new QuotaReading(RoomyQuota, DateTimeOffset.Now));
        await uploader.Finished.Task.WaitAsync(cancellation.Token);

        Assert.Equal([first, first, second], uploader.Uploaded);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task StaysStoppedWhenTheQuotaHasRoomForLessThanTheCapture()
    {
        using var queue = NewQueue();
        queue.Add(Capture());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader([new UploadResult(UploadStatus.TierFull, Quota: FullQuota)], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        while (queue.Stats.State != QueueState.Full)
        {
            await Task.Yield();
        }

        // Images fit, but only 500 bytes are left and the capture takes 1,000.
        var tight = RoomyQuota with { Bytes = new Usage(9_500, 10_000) };
        queue.NoteQuota(new QuotaReading(tight, DateTimeOffset.Now));

        Assert.Equal(QueueState.Full, queue.Stats.State);

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task PausesOnARefusedTokenAndGoesOnOnlyWhenResumed()
    {
        using var queue = NewQueue();
        var capture = Capture();
        queue.Add(capture);
        var refused = 0;
        queue.TokenRefused += () => refused++;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader([new UploadResult(UploadStatus.Unauthorized, Reason: "401"), Confirmed], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        while (queue.Stats.State != QueueState.Paused)
        {
            await Task.Yield();
        }

        // Waking it for another reason, such as a new capture, does not end the pause.
        queue.Wake();
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal((1, 1), (uploader.Uploaded.Count, refused));
        Assert.Equal(1, queue.WaitingCount);
        Assert.Empty(_keeper.Deleted);

        queue.Resume();
        await uploader.Finished.Task.WaitAsync(cancellation.Token);

        Assert.Equal([capture, capture], uploader.Uploaded);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task NotesTheQuotaOfAConfirmedUpload()
    {
        using var queue = NewQueue();
        queue.Add(Capture());

        await RunAsync(queue, new UploadResult(UploadStatus.Confirmed, Quota: RoomyQuota));

        Assert.Equal(RoomyQuota, queue.Stats.Quota!.Quota);
    }

    private static readonly Quota FullQuota = new(new Usage(50, 50), new Usage(1_000, 10_000), new UploadRate(30, 29, null));
    private static readonly Quota RoomyQuota = new(new Usage(10, 50), new Usage(1_000, 10_000), new UploadRate(30, 29, null));

    private int _captures;
    private string? _account = "a@example.com";
    private readonly FakeKeeper _keeper = new();

    private StoredCapture Capture(string account = "a@example.com") => new(
        Guid.CreateVersion7(),
        account,
        new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero).AddMinutes(_captures++),
        new ProgramDetails("Game", "game.exe"),
        "game.webp",
        1000);

    private UploadQueue NewQueue() => new(
        () => _account,
        _keeper,
        (wait, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            _waits.Add(wait);

            return Task.CompletedTask;
        });

    private sealed class FakeKeeper : ICaptureKeeper
    {
        public bool DeleteFails { get; set; }

        public List<StoredCapture> Deleted { get; } = [];

        public Dictionary<Guid, string> Failed { get; } = [];

        public List<Guid> Cleared { get; } = [];

        public void Delete(StoredCapture capture)
        {
            if (DeleteFails)
            {
                throw new IOException("In use.");
            }

            Deleted.Add(capture);
        }

        public StoredCapture MarkFailed(StoredCapture capture, string reason)
        {
            Failed[capture.Id] = reason;

            return capture with { FailedReason = reason };
        }

        public StoredCapture ClearFailed(StoredCapture capture)
        {
            Cleared.Add(capture.Id);

            return capture with { FailedReason = null };
        }
    }

    /// <summary>Runs the queue through one scripted result per attempt.</summary>
    private static async Task<List<StoredCapture>> RunAsync(UploadQueue queue, params UploadResult?[] results)
    {
        // A queue that stops asking for results would otherwise hang the test.
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(
            TestContext.Current.CancellationToken);
        cancellation.CancelAfter(TimeSpan.FromSeconds(10));

        var uploader = new ScriptedUploader(results, cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        await uploader.Finished.Task.WaitAsync(cancellation.Token);

        // The queue settles the last capture, then waits for another, until cancelled.
        while (queue.WaitingCount > 0)
        {
            await Task.Yield();
        }

        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        return uploader.Uploaded;
    }

    /// <summary>
    /// Answers each attempt with the next result. After the last one it signals the end, or cancels the
    /// queue if there is nothing left to answer.
    /// </summary>
    private sealed class ScriptedUploader(UploadResult?[] results, CancellationTokenSource cancellation)
        : ICaptureUploader
    {
        private int _next;

        public List<StoredCapture> Uploaded { get; } = [];

        public Action? AfterAttempt { get; init; }

        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<UploadResult> UploadAsync(StoredCapture capture, CancellationToken cancellationToken)
        {
            if (_next == results.Length)
            {
                cancellation.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            Uploaded.Add(capture);
            var result = results[_next++];
            AfterAttempt?.Invoke();

            if (_next == results.Length)
            {
                Finished.SetResult();
            }

            return result is { } value
                ? Task.FromResult(value)
                : Task.FromException<UploadResult>(new HttpRequestException("No network."));
        }
    }

    [Fact]
    public async Task UploadsACaptureTakenWithoutAnAccountUnderTheConnectedOne()
    {
        using var queue = NewQueue();
        var unassigned = Capture(StoredCapture.NoAccount);
        queue.Add(unassigned);

        var uploaded = await RunAsync(queue, Confirmed);

        Assert.Equal([unassigned], uploaded);
        Assert.Equal([unassigned], _keeper.Deleted);
    }

    [Fact]
    public async Task UploadsACaptureTakenWithoutAnAccountUnderAnAccountThatConnectsLater()
    {
        _account = null;
        using var queue = NewQueue();
        var unassigned = Capture(StoredCapture.NoAccount);
        queue.Add(unassigned);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var uploader = new ScriptedUploader([Confirmed], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        Assert.Empty(uploader.Uploaded);

        _account = "b@example.com";
        queue.Wake();
        await uploader.Finished.Task.WaitAsync(cancellation.Token);

        Assert.Equal([unassigned], uploader.Uploaded);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
    }

    [Fact]
    public async Task SendsNothingForACaptureTakenWithoutAnAccountWhileNoAccountIsKnown()
    {
        _account = null;
        using var queue = NewQueue();
        queue.Add(Capture(StoredCapture.NoAccount));
        using var cancellation = new CancellationTokenSource();
        var uploader = new ScriptedUploader([Confirmed], cancellation);
        var run = queue.RunAsync(uploader, cancellation.Token);

        await Task.Delay(300, TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        Assert.Empty(uploader.Uploaded);
        Assert.Empty(_keeper.Deleted);
        Assert.Equal([(StoredCapture.NoAccount, 1)], queue.CountsByAccount());
    }

    [Fact]
    public void DeletesOnlyTheCapturesTakenWithoutAnAccountWhenAskedToDeleteThose()
    {
        using var queue = NewQueue();
        var mine = Capture();
        var unassigned = Capture(StoredCapture.NoAccount);
        queue.Add(mine);
        queue.Add(unassigned);

        var deleted = queue.DeleteAccount(StoredCapture.NoAccount);

        Assert.Equal(1, deleted);
        Assert.Equal([unassigned], _keeper.Deleted);
        Assert.Equal([("a@example.com", 1)], queue.CountsByAccount());
    }
}
