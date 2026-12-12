using Cluenaut.Capture.Compression;
using Cluenaut.Tray.SignIn;
using Cluenaut.Tray.Store;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.Tests;

public sealed class StatusTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 18, 30, 0, TimeSpan.Zero);

    private static ServerContact Reached(DateTimeOffset at) => new(true, at, null);

    private static ServerContact Unreachable(DateTimeOffset since, DateTimeOffset at) => new(false, at, since);

    private static LastUpload Upload(DateTimeOffset at) => new(at, "Game", 2048);

    [Theory]
    [InlineData(false, null, "Not connected")]
    [InlineData(false, "a@example.test", "Not connected")]
    [InlineData(true, null, "Connected")]
    [InlineData(true, "a@example.test", "Connected as a@example.test")]
    public void SaysWhoIsSignedIn(bool signedIn, string? email, string expected)
    {
        Assert.Equal(expected, StatusText.Account(signedIn, email));
    }

    [Fact]
    public void AsksToSignInBeforeTalkingAboutTheConnection()
    {
        var text = StatusText.Connection(false, Reached(Now), null, Now);

        Assert.Contains("Connect", text);
    }

    [Fact]
    public void SaysTheConnectionWasNotCheckedYet()
    {
        Assert.Equal("Not checked yet", StatusText.Connection(true, null, null, Now));
    }

    [Fact]
    public void SaysWhenTheServerWasLastReached()
    {
        var text = StatusText.Connection(true, Reached(Now.AddMinutes(-5)), null, Now);

        Assert.Equal("Connected, last contact 18:25:00", text);
    }

    [Fact]
    public void SaysSinceWhenTheServerCannotBeReached()
    {
        var text = StatusText.Connection(true, Unreachable(Now.AddHours(-1), Now.AddSeconds(-30)), null, Now);

        Assert.Equal("Cannot reach the server since 17:30:00", text);
    }

    [Fact]
    public void TrustsAnUploadThatCameAfterAFailedCheck()
    {
        var text = StatusText.Connection(
            true,
            Unreachable(Now.AddMinutes(-10), Now.AddMinutes(-10)),
            Upload(Now.AddMinutes(-1)),
            Now);

        Assert.Equal("Connected, last contact 18:29:00", text);
    }

    [Fact]
    public void TrustsAFailedCheckThatCameAfterTheLastUpload()
    {
        var text = StatusText.Connection(
            true,
            Unreachable(Now.AddMinutes(-2), Now.AddMinutes(-1)),
            Upload(Now.AddMinutes(-10)),
            Now);

        Assert.Equal("Cannot reach the server since 18:28:00", text);
    }

    [Fact]
    public void UsesTheNewerOfACheckAndAnUpload()
    {
        var text = StatusText.Connection(true, Reached(Now.AddMinutes(-1)), Upload(Now.AddMinutes(-9)), Now);

        Assert.Equal("Connected, last contact 18:29:00", text);
    }

    [Fact]
    public void AddsTheDateWhenTheContactWasNotToday()
    {
        var text = StatusText.Connection(true, Reached(Now.AddDays(-1)), null, Now);

        Assert.Equal("Connected, last contact 1 Dec 18:30", text);
    }

    [Theory]
    [InlineData(null, "Version 1.0.0")]
    [InlineData("not a version", "Version 1.0.0")]
    [InlineData("1.0.0", "Version 1.0.0, up to date")]
    [InlineData("0.9.0", "Version 1.0.0, up to date")]
    [InlineData("1.2.0", "Version 1.0.0, version 1.2.0 is available")]
    public void ComparesTheVersionWithTheLatest(string? latest, string expected)
    {
        Assert.Equal(expected, StatusText.Version(latest, new Version(1, 0, 0, 0)));
    }

    [Fact]
    public void ListsTheOptionsFromTheServer()
    {
        var lines = StatusText.Options(new UploadOptions(8_294_400, 614_400));

        Assert.Equal(
            [
                "Largest image: 8,294,400 pixels",
                "Largest file: 600 KB",
            ],
            lines);
    }

    [Fact]
    public void CountsTheUploads()
    {
        var stats = new UploadStats(2, 1, 5, Upload(Now.AddMinutes(-3)), null);

        Assert.Equal(
            [
                "Uploaded: 5",
                "Waiting: 2",
                "Failed for good: 1",
                "Last upload: 18:27:00, \"Game\", 2 KB",
            ],
            StatusText.Uploads(stats, Now));
    }

    [Fact]
    public void SaysNoUploadWasMadeYet()
    {
        var lines = StatusText.Uploads(new UploadStats(0, 0, 0, null, null), Now);

        Assert.Contains("Last upload: none yet", lines);
        Assert.DoesNotContain(lines, line => line.StartsWith("Last problem", StringComparison.Ordinal));
    }

    [Fact]
    public void ReportsTheLastProblem()
    {
        var lines = StatusText.Uploads(new UploadStats(1, 0, 0, null, "507 tier_full"), Now);

        Assert.Equal("Last problem: 507 tier_full", lines[^1]);
    }

    private static UploadStats Stats(QueueState state, int waiting = 3, DateTimeOffset? until = null) =>
        new(waiting, 0, 0, null, null, state, until);

    [Theory]
    [InlineData((int)QueueState.Idle, 0, "Nothing is waiting to upload.")]
    [InlineData((int)QueueState.Uploading, 3, "Uploading: 3 captures wait.")]
    [InlineData((int)QueueState.Uploading, 1, "Uploading: 1 capture waits.")]
    [InlineData((int)QueueState.Retrying, 2, "The last upload did not go through, and the app will try again: 2 captures wait.")]
    [InlineData((int)QueueState.Paused, 2, "Stopped because the server refused this PC: 2 captures wait. Connect again to go on.")]
    public void SaysWhatTheQueueIsDoing(int state, int waiting, string expected)
    {
        Assert.Equal(expected, StatusText.Queue(Stats((QueueState)state, waiting), Now));
    }

    [Fact]
    public void SaysWhenUploadsGoOnAfterTheRateLimit()
    {
        var text = StatusText.Queue(Stats(QueueState.RateLimited, until: Now.AddMinutes(12)), Now);

        Assert.Equal("Waiting until 18:42:00 because of the upload rate limit: 3 captures wait.", text);
    }

    [Fact]
    public void SaysThatAFullQuotaStopsTheQueue()
    {
        var text = StatusText.Queue(Stats(QueueState.Full), Now);

        Assert.StartsWith("Stopped because your quota is full: 3 captures wait.", text);
        Assert.Contains("web app", text);
    }

    [Fact]
    public void ShowsTheQuotaWithTheTimeItWasReported()
    {
        var quota = new Quota(new Usage(12, 50), new Usage(1_572_864, 2_097_152), new UploadRate(30, 4, null));

        var lines = StatusText.Quota(new QuotaReading(quota, Now.AddMinutes(-5)), Now);

        Assert.Equal(["Images kept: 12 of 50", "Space used: 1.5 MB of 2 MB", "Reported 18:25:00"], lines);
    }

    [Fact]
    public void SaysWhenNoQuotaWasReported()
    {
        Assert.Equal(["Not reported yet"], StatusText.Quota(null, Now));
    }

    [Fact]
    public void ShowsHowFullTheCapturesFolderIs()
    {
        var lines = StatusText.Captures(@"D:\Captures", new StoreUsage(12, 40_500_000), 200, 1_000_000_000, []);

        Assert.Equal([@"Folder: D:\Captures", "Holds 12 of 200 captures, 40.5 MB of 1000 MB"], lines);
    }

    [Fact]
    public void SaysWhenTheCapturesFolderIsUnavailable()
    {
        var lines = StatusText.Captures(@"E:\Captures", null, 200, 1_000_000_000, []);

        Assert.Contains("unavailable", lines[1]);
    }

    [Fact]
    public void ListsTheCapturesOfOtherAccounts()
    {
        var lines = StatusText.Captures(@"D:\Captures", new StoreUsage(4, 1000), 200, 1_000_000_000, [("b@example.com", 3), ("c@example.com", 1)]);

        Assert.Equal("For b@example.com: 3 captures wait, and upload when you connect as them", lines[2]);
        Assert.Equal("For c@example.com: 1 capture waits, and upload when you connect as them", lines[3]);
    }

    [Fact]
    public void ShowsNoProblemWhenAllIsWell()
    {
        Assert.Null(StatusText.Problem(false, Stats(QueueState.Uploading)));
        Assert.Null(StatusText.Problem(false, Stats(QueueState.RateLimited)));
        Assert.Null(StatusText.Problem(false, Stats(QueueState.Retrying)));
    }

    [Fact]
    public void ShowsTheMostImportantProblemFirst()
    {
        var failedAndFull = Stats(QueueState.Full) with { Failed = 2 };

        Assert.Contains("refused", StatusText.Problem(true, failedAndFull));
        Assert.Equal("your quota is full", StatusText.Problem(false, failedAndFull));
        Assert.Equal("2 uploads failed", StatusText.Problem(false, Stats(QueueState.Idle) with { Failed = 2 }));
        Assert.Equal("1 upload failed", StatusText.Problem(false, Stats(QueueState.Idle) with { Failed = 1 }));
    }

    [Fact]
    public void ListsWhatIsLeftToSetUp()
    {
        Assert.Equal(2, StatusText.Setup(false, false).Count);
        Assert.Contains("Connect", Assert.Single(StatusText.Setup(false, true)));
        Assert.Contains("key", Assert.Single(StatusText.Setup(true, false)));
    }

    [Fact]
    public void HasNothingToSetUpOnceConnectedWithAKey()
    {
        Assert.Empty(StatusText.Setup(true, true));
    }

    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GivesTheReasonTheServerCannotBeReached()
    {
        var contact = new ServerContact(false, Noon, Noon, "the server answered 503");

        Assert.EndsWith(": the server answered 503", StatusText.Connection(true, contact, null, Noon));
    }

    [Fact]
    public void WarnsWhenConnectedButTheServerCannotBeReached()
    {
        var unreachable = new ServerContact(false, Noon, Noon);

        Assert.Contains("captures wait", StatusText.ConnectionWarning(true, unreachable));
    }

    [Fact]
    public void DoesNotWarnWhenAllIsWellOrNotConnected()
    {
        Assert.Null(StatusText.ConnectionWarning(true, new ServerContact(true, Noon, null)));
        Assert.Null(StatusText.ConnectionWarning(true, null));
        Assert.Null(StatusText.ConnectionWarning(false, new ServerContact(false, Noon, Noon)));
    }

    [Fact]
    public void ShowsTheRefusedTokenOnTheIconAndNothingForAnIdleQueue()
    {
        var idle = Stats(QueueState.Idle);

        Assert.Null(StatusText.Problem(false, idle));
        Assert.Contains("refused this PC", StatusText.Problem(true, idle));
    }

    [Theory]
    [InlineData(0, "0 captures")]
    [InlineData(1, "1 capture")]
    [InlineData(2, "2 captures")]
    public void CountsInTheSingularOrThePlural(int count, string expected)
    {
        Assert.Equal(expected, StatusText.Count(count, "capture"));
    }

    [Theory]
    [InlineData("Signed", "Connected. Your captures will upload.")]
    [InlineData("Denied", "This PC was not connected.")]
    [InlineData("BrowserFailed", "The browser could not be opened.")]
    public void SaysHowConnectingEnded(string outcome, string expected)
    {
        Assert.Equal(expected, StatusText.Connect(new SignInResult(Enum.Parse<SignInOutcome>(outcome))));
    }

    [Theory]
    [InlineData("InvalidGrant", "expired or was already used")]
    [InlineData("RateLimited", "Too many attempts")]
    [InlineData("Unreachable", "could not be reached")]
    [InlineData("ServerError", "refused the connection")]
    public void SaysWhyTheServerDidNotConnect(string error, string expected)
    {
        var failed = new SignInResult(SignInOutcome.ExchangeFailed, new ExchangeResult(null, null, Enum.Parse<ExchangeError>(error)));

        Assert.Contains(expected, StatusText.Connect(failed));
    }

    [Theory]
    [InlineData("a@example.com", "of a@example.com")]
    [InlineData("", "taken without an account")]
    public void SaysWhoseCapturesTheyAre(string account, string expected)
    {
        Assert.Equal(expected, StatusText.Owner(account));
    }

    [Fact]
    public void ListsTheCapturesTakenWithoutAnAccountAsWaitingForAConnection()
    {
        var lines = StatusText.Captures(@"D:\Captures", new StoreUsage(3, 1000), 200, 1_000_000_000, [("", 2)]);

        Assert.Equal("2 captures taken without an account, uploading once you connect", lines[2]);
    }
}
