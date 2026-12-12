using Cluenaut.Capture.Compression;
using Cluenaut.Capture.Programs;
using Cluenaut.Tray.Store;

namespace Cluenaut.Tray.Tests;

/// <summary>Uses its own temporary folder, never the real captures folder.</summary>
public sealed class CaptureStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());

    private string Folder => Path.Combine(_root, "captures");

    public CaptureStoreTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static PendingCapture Capture(int size = 1000, DateTimeOffset? at = null, Guid? id = null) =>
        new(
            id ?? Guid.CreateVersion7(),
            at ?? DateTimeOffset.Now,
            new ProgramDetails("Esoteric Ebb", "EsotericEbb.exe"),
            new CompressedImage(new byte[size], 75, 3840, 2160, 1));

    [Fact]
    public void ListsWhatItSavedAfterARestart()
    {
        var capture = Capture();
        new CaptureStore(Folder).Save("a@example.com", capture);

        var listing = new CaptureStore(Folder).List();

        var stored = Assert.Single(listing.Captures);
        Assert.Empty(listing.Problems);
        Assert.Equal(capture.Id, stored.Id);
        Assert.Equal("a@example.com", stored.Account);
        Assert.Equal(capture.CapturedAt, stored.CapturedAt);
        Assert.Equal("Esoteric Ebb", stored.Program.ExecutableTitle);
        Assert.Equal("EsotericEbb.exe", stored.Program.Executable);
        Assert.Equal(1000, stored.Size);
    }

    [Fact]
    public void ListsTheOldestFirst()
    {
        var store = new CaptureStore(Folder);
        var now = DateTimeOffset.Now;
        var newer = Capture(at: now);
        var older = Capture(at: now.AddMinutes(-5));

        store.Save("a@example.com", newer);
        store.Save("a@example.com", older);

        Assert.Equal([older.Id, newer.Id], store.List().Captures.Select(c => c.Id));
    }

    [Fact]
    public void ReadsBackTheImage()
    {
        var store = new CaptureStore(Folder);
        var capture = Capture(size: 10);
        Array.Fill(capture.Image.Data, (byte)7);

        var stored = store.Save("a@example.com", capture);

        Assert.Equal(capture.Image.Data, store.ReadImage(stored));
    }

    [Fact]
    public void LeavesNoTemporaryFile()
    {
        new CaptureStore(Folder).Save("a@example.com", Capture());

        Assert.DoesNotContain(Directory.GetFiles(Folder), f => f.EndsWith(".tmp"));
    }

    [Fact]
    public void IgnoresTemporaryFilesWhenListing()
    {
        var store = new CaptureStore(Folder);
        store.Save("a@example.com", Capture());
        File.WriteAllBytes(Path.Combine(Folder, Guid.NewGuid() + ".webp.tmp"), [1]);

        var listing = store.List();

        Assert.Single(listing.Captures);
        Assert.Empty(listing.Problems);
    }

    [Fact]
    public void ReportsAnImageWithoutDetailsAndLeavesIt()
    {
        var store = new CaptureStore(Folder);
        Directory.CreateDirectory(Folder);
        var orphan = Path.Combine(Folder, Guid.NewGuid() + ".webp");
        File.WriteAllBytes(orphan, [1, 2, 3]);

        var listing = store.List();

        Assert.Empty(listing.Captures);
        Assert.Equal(orphan, Assert.Single(listing.Problems).Path);
        Assert.True(File.Exists(orphan));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"capture_id":"00000000-0000-0000-0000-000000000000","account":"a@example.com","captured_at":"2026-12-03T10:00:00+00:00","executable_title":"Game"}""")]
    [InlineData("""{"capture_id":"11111111-1111-1111-1111-111111111111","account":"a@example.com","captured_at":"2026-12-03T10:00:00+00:00","executable_title":"Game"}""")]
    public void ReportsInvalidDetailsAndLeavesBothFiles(string details)
    {
        var store = new CaptureStore(Folder);
        Directory.CreateDirectory(Folder);
        var id = Guid.CreateVersion7();
        var image = Path.Combine(Folder, id + ".webp");
        var json = Path.Combine(Folder, id + ".json");
        File.WriteAllBytes(image, [1]);
        File.WriteAllText(json, details);

        var listing = store.List();

        Assert.Empty(listing.Captures);
        Assert.Contains(listing.Problems, p => p.Path == json);
        Assert.True(File.Exists(image));
        Assert.True(File.Exists(json));
    }

    [Fact]
    public void DeletesOnlyWhenAsked()
    {
        var store = new CaptureStore(Folder);
        var first = store.Save("a@example.com", Capture());
        var second = store.Save("a@example.com", Capture());

        store.Delete(first);

        Assert.Equal([second.Id], store.List().Captures.Select(c => c.Id));
        Assert.Equal(2, Directory.GetFiles(Folder).Length);
    }

    [Fact]
    public void KeepsAFailedCaptureFailedAfterARestartUntilItIsCleared()
    {
        var store = new CaptureStore(Folder);
        var stored = store.Save("a@example.com", Capture());

        var failed = store.MarkFailed(stored, "422 invalid_request");

        Assert.Equal("422 invalid_request", failed.FailedReason);
        Assert.Equal("422 invalid_request", Assert.Single(new CaptureStore(Folder).List().Captures).FailedReason);

        store.ClearFailed(failed);

        Assert.Null(Assert.Single(new CaptureStore(Folder).List().Captures).FailedReason);
    }

    [Fact]
    public void KeepsTheSteamTitle()
    {
        var store = new CaptureStore(Folder);
        var capture = Capture() with { Program = new ProgramDetails("Game", "game.exe", "Game: The Title") };

        store.Save("a@example.com", capture);

        Assert.Equal("Game: The Title", Assert.Single(new CaptureStore(Folder).List().Captures).Program.SteamTitle);
    }

    [Fact]
    public void KeepsTheDetailsWhenMarkingAFailure()
    {
        var store = new CaptureStore(Folder);
        var stored = store.Save("a@example.com", Capture());

        store.MarkFailed(stored, "413 image_too_large");

        var listed = Assert.Single(store.List().Captures);
        Assert.Equal(stored with { FailedReason = "413 image_too_large" }, listed);
        Assert.DoesNotContain(Directory.GetFiles(Folder), f => f.EndsWith(".tmp"));
    }

    [Fact]
    public void AcceptsAFolderItCanWriteToAndMakesIt()
    {
        var folder = Path.Combine(_root, "elsewhere");

        Assert.Null(CaptureStore.Check(folder));
        Assert.True(Directory.Exists(folder));
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Theory]
    [InlineData("")]
    [InlineData("captures")]
    [InlineData("..\\captures")]
    public void RefusesAFolderThatIsNotAbsolute(string folder)
    {
        Assert.Contains("absolute", CaptureStore.Check(folder));
    }

    [Fact]
    public void RefusesAFolderWhoseParentDoesNotExist()
    {
        var folder = Path.Combine(_root, "gone", "captures");

        Assert.Contains("cannot be found", CaptureStore.Check(folder));
        Assert.False(Directory.Exists(Path.Combine(_root, "gone")));
    }

    [Fact]
    public void RefusesAFolderThatIsAFile()
    {
        var file = Path.Combine(_root, "file");
        File.WriteAllText(file, "x");

        Assert.NotNull(CaptureStore.Check(file));
    }

    [Fact]
    public void MovesTheCapturesToTheNewFolderAndLeavesNoneBehind()
    {
        var store = new CaptureStore(Folder);
        var first = Capture(size: 10);
        var second = Capture(size: 20);
        store.Save("a@example.com", first);
        store.Save("b@example.com", second);
        var failed = store.List().Captures.First(c => c.Id == second.Id);
        store.MarkFailed(failed, "422");
        var target = Path.Combine(_root, "new");

        var moved = store.MoveTo(target);
        store.SetFolder(target);

        Assert.Equal(2, moved);
        Assert.Equal(store.List().Captures.Select(c => c.Id).Order(), new[] { first.Id, second.Id }.Order());
        Assert.Equal("422", store.List().Captures.Single(c => c.Id == second.Id).FailedReason);
        Assert.Empty(Directory.GetFiles(Folder));
        Assert.DoesNotContain(Directory.GetFiles(target), f => f.EndsWith(".tmp"));
    }

    [Fact]
    public void LeavesFilesThatAreNotCapturesWhereTheyAre()
    {
        var store = new CaptureStore(Folder);
        store.Save("a@example.com", Capture());
        var stray = Path.Combine(Folder, "notes.txt");
        File.WriteAllText(stray, "mine");

        store.MoveTo(Path.Combine(_root, "new"));

        Assert.True(File.Exists(stray));
    }

    [Fact]
    public void ChangesNothingWhenTheNewFolderIsTooFull()
    {
        var store = new CaptureStore(Folder, maxCaptures: 2);
        store.Save("a@example.com", Capture());
        store.Save("a@example.com", Capture());
        var target = Path.Combine(_root, "new");
        new CaptureStore(target).Save("a@example.com", Capture());

        var error = Assert.Throws<CaptureStoreException>(() => store.MoveTo(target));

        Assert.Equal(StoreFailure.Full, error.Failure);
        Assert.Equal(2, store.List().Captures.Count);
        Assert.Single(Directory.GetFiles(target, "*.webp"));
    }

    [Fact]
    public void ChangesNothingWhenTheNewFolderCannotBeUsed()
    {
        var store = new CaptureStore(Folder);
        store.Save("a@example.com", Capture());

        Assert.Throws<CaptureStoreException>(() => store.MoveTo(Path.Combine(_root, "gone", "new")));
        Assert.Throws<CaptureStoreException>(() => store.MoveTo("relative"));

        Assert.Single(store.List().Captures);
    }

    [Fact]
    public void RefusesToMoveFromAnUnavailableFolder()
    {
        var store = new CaptureStore(Path.Combine(_root, "unplugged"));

        var error = Assert.Throws<CaptureStoreException>(() => store.MoveTo(Path.Combine(_root, "new")));

        Assert.Equal(StoreFailure.Unavailable, error.Failure);
    }

    [Fact]
    public void AppliesNewLimitsAtOnce()
    {
        var store = new CaptureStore(Folder);
        store.Save("a@example.com", Capture());
        store.Save("a@example.com", Capture());

        store.SetLimits(2, 1_000_000);

        Assert.Equal(StoreFailure.Full, Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture())).Failure);
        Assert.Equal((2, 1_000_000), (store.MaxCaptures, store.MaxBytes));
    }

    [Fact]
    public void KeepsTheDefaultLimitsInStepWithTheSharedOnes()
    {
        Assert.Equal(Cluenaut.Shared.CaptureLimits.MaxCaptures, CaptureStore.DefaultMaxCaptures);
        Assert.Equal(
            Cluenaut.Shared.CaptureLimits.MaxMegabytes * Cluenaut.Shared.CaptureLimits.BytesPerMegabyte,
            CaptureStore.DefaultMaxBytes);
    }

    [Fact]
    public void KeepsTheCapturesOfEveryAccount()
    {
        var store = new CaptureStore(Folder);
        store.Save("a@example.com", Capture());
        store.Save("b@example.com", Capture());

        Assert.Equal(["a@example.com", "b@example.com"], store.List().Captures.Select(c => c.Account).Order());
    }

    [Fact]
    public void RefusesACaptureBeyondTheCountLimit()
    {
        var store = new CaptureStore(Folder, maxCaptures: 2);
        store.Save("a@example.com", Capture());
        store.Save("b@example.com", Capture());

        var error = Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture()));

        Assert.Equal(StoreFailure.Full, error.Failure);
        Assert.Equal(2, store.List().Captures.Count);
    }

    [Fact]
    public void RefusesACaptureBeyondTheSizeLimit()
    {
        var store = new CaptureStore(Folder, maxBytes: 5000);
        store.Save("a@example.com", Capture(size: 2000));

        var error = Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture(size: 3500)));

        Assert.Equal(StoreFailure.Full, error.Failure);
    }

    [Fact]
    public void MakesRoomWhenACaptureIsDeleted()
    {
        var store = new CaptureStore(Folder, maxCaptures: 1);
        var stored = store.Save("a@example.com", Capture());
        Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture()));

        store.Delete(stored);

        store.Save("a@example.com", Capture());
    }

    [Fact]
    public void CountsTheFilesOfCapturesThatAreNotListedAsCaptures()
    {
        var store = new CaptureStore(Folder, maxCaptures: 1);
        Directory.CreateDirectory(Folder);
        File.WriteAllBytes(Path.Combine(Folder, Guid.NewGuid() + ".webp"), [1]);

        var error = Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture()));

        Assert.Equal(StoreFailure.Full, error.Failure);
    }

    [Fact]
    public void ReportsItsUsage()
    {
        var store = new CaptureStore(Folder);
        store.Save("a@example.com", Capture(size: 1000));
        store.Save("a@example.com", Capture(size: 500));

        var usage = store.Usage();

        Assert.Equal(2, usage.Count);
        Assert.True(usage.Bytes > 1500);
    }

    [Fact]
    public void MakesTheFolderWhenItsParentExists()
    {
        new CaptureStore(Folder).Save("a@example.com", Capture());

        Assert.True(Directory.Exists(Folder));
    }

    [Fact]
    public void RefusesAFolderWhoseParentIsGoneAndWritesNowhereElse()
    {
        var folder = Path.Combine(_root, "unplugged", "captures");
        var store = new CaptureStore(folder);

        var error = Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture()));

        Assert.Equal(StoreFailure.Unavailable, error.Failure);
        Assert.False(Directory.Exists(Path.Combine(_root, "unplugged")));
        Assert.Equal([], Directory.GetFileSystemEntries(_root));
    }

    [Fact]
    public void RefusesARelativeFolder()
    {
        var store = new CaptureStore("captures");

        var error = Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture()));

        Assert.Equal(StoreFailure.Unavailable, error.Failure);
        Assert.False(Directory.Exists("captures"));
    }

    [Fact]
    public void DoesNotListAMissingFolderAsEmpty()
    {
        var store = new CaptureStore(Path.Combine(_root, "gone"));

        Assert.Equal(StoreFailure.Unavailable, Assert.Throws<CaptureStoreException>(() => store.List()).Failure);
    }

    [Fact]
    public void PicksTheCapturesUpAgainFromAFolderThatWasMoved()
    {
        var capture = Capture();
        new CaptureStore(Folder).Save("a@example.com", capture);
        var moved = Path.Combine(_root, "moved");
        Directory.Move(Folder, moved);

        var listing = new CaptureStore(moved).List();

        Assert.Equal(capture.Id, Assert.Single(listing.Captures).Id);
    }

    private sealed class FakeTime : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => 1000;

        public override long GetTimestamp() => _now;

        public void Advance(TimeSpan by) => _now += (long)by.TotalMilliseconds;
    }

    private static void AssertUsageIsWhatAListingFinds(CaptureStore store, string folder)
    {
        Assert.Equal(new CaptureStore(folder).Usage(), store.Usage());
    }

    [Fact]
    public void KeepsItsUsageInStepWithWhatItSavesDeletesAndMarks()
    {
        var store = new CaptureStore(Folder, time: new FakeTime());
        var first = store.Save("a@example.com", Capture(1000));
        var second = store.Save("a@example.com", Capture(2500));
        AssertUsageIsWhatAListingFinds(store, Folder);

        var failed = store.MarkFailed(second, "422 invalid_request, with a longer reason than before");
        AssertUsageIsWhatAListingFinds(store, Folder);

        store.ClearFailed(failed);
        AssertUsageIsWhatAListingFinds(store, Folder);

        store.Delete(first);
        AssertUsageIsWhatAListingFinds(store, Folder);
        Assert.Equal(1, store.Usage().Count);
    }

    [Fact]
    public void DoesNotListTheFolderForEachCapture()
    {
        var time = new FakeTime();
        var store = new CaptureStore(Folder, time: time);
        store.Save("a@example.com", Capture());

        // A file that someone else adds is not noticed until the usage is old.
        File.WriteAllBytes(Path.Combine(Folder, Guid.NewGuid() + ".webp"), new byte[500]);

        Assert.Equal(1, store.Usage().Count);

        time.Advance(TimeSpan.FromSeconds(31));

        Assert.Equal(2, store.Usage().Count);
    }

    [Fact]
    public void ReadsTheUsageAgainAfterAnotherFolderIsChosen()
    {
        var store = new CaptureStore(Folder, time: new FakeTime());
        store.Save("a@example.com", Capture());
        var other = Path.Combine(_root, "other");
        Directory.CreateDirectory(other);

        store.SetFolder(other);

        Assert.Equal(new StoreUsage(0, 0), store.Usage());
    }

    [Fact]
    public void StillRefusesACaptureWhenTheCachedUsageIsFull()
    {
        var store = new CaptureStore(Folder, maxCaptures: 2, time: new FakeTime());
        store.Save("a@example.com", Capture());
        store.Save("a@example.com", Capture());

        var e = Assert.Throws<CaptureStoreException>(() => store.Save("a@example.com", Capture()));

        Assert.Equal(StoreFailure.Full, e.Failure);
    }

    [Fact]
    public void LeavesOutTheCapturesItIsToldToSkipWithoutReadingThem()
    {
        var store = new CaptureStore(Folder);
        var known = store.Save("a@example.com", Capture());
        var fresh = store.Save("a@example.com", Capture());

        // Details that cannot be read are not reported either, since the file is not read.
        File.WriteAllText(Path.ChangeExtension(known.ImagePath, ".json"), "not json");

        var listing = store.List(id => id == known.Id);

        Assert.Equal([fresh.Id], listing.Captures.Select(c => c.Id));
        Assert.Empty(listing.Problems);
        Assert.Single(store.List(id => false).Problems);
    }

    [Fact]
    public void KeepsACaptureTakenWithoutAnAccountAcrossARestart()
    {
        var capture = Capture();
        new CaptureStore(Folder).Save(StoredCapture.NoAccount, capture);

        var listing = new CaptureStore(Folder).List();

        var stored = Assert.Single(listing.Captures);
        Assert.Empty(listing.Problems);
        Assert.Equal(capture.Id, stored.Id);
        Assert.Equal(StoredCapture.NoAccount, stored.Account);
        Assert.False(stored.HasAccount);
    }

    [Fact]
    public void KeepsNoAccountWhenMarkingACaptureFailed()
    {
        var store = new CaptureStore(Folder);
        var saved = store.Save(StoredCapture.NoAccount, Capture());

        store.MarkFailed(saved, "422");

        var stored = Assert.Single(store.List().Captures);
        Assert.False(stored.HasAccount);
        Assert.Equal("422", stored.FailedReason);
    }

    [Theory]
    [InlineData("""{"capture_id":"{id}","captured_at":"2026-12-03T10:00:00+00:00","executable_title":"Game"}""")]
    [InlineData("""{"capture_id":"{id}","account":null,"captured_at":"2026-12-03T10:00:00+00:00","executable_title":"Game"}""")]
    public void StillReportsDetailsThatHaveNoAccountAtAll(string details)
    {
        var store = new CaptureStore(Folder);
        Directory.CreateDirectory(Folder);
        var id = Guid.CreateVersion7();
        File.WriteAllBytes(Path.Combine(Folder, id + ".webp"), [1]);
        File.WriteAllText(Path.Combine(Folder, id + ".json"), details.Replace("{id}", id.ToString()));

        var listing = store.List();

        Assert.Empty(listing.Captures);
        Assert.Single(listing.Problems);
    }
}
