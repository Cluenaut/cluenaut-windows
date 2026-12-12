namespace Cluenaut.Tray.Tests;

public sealed class ActivityLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 18, 30, 5, TimeSpan.Zero);

    [Fact]
    public void IsEmptyAtFirst()
    {
        Assert.Empty(new ActivityLog().Entries);
    }

    [Fact]
    public void ListsTheNewestFirstWithTheTime()
    {
        var log = new ActivityLog();

        log.Add("Connected.", Now);
        log.Add("Disconnected.", Now.AddMinutes(1));

        Assert.Equal(["18:31:05  Disconnected.", "18:30:05  Connected."], log.Entries);
    }

    [Fact]
    public void ForgetsTheOldestBeyondItsCapacity()
    {
        var log = new ActivityLog(capacity: 2);

        log.Add("one", Now);
        log.Add("two", Now);
        log.Add("three", Now);

        Assert.Equal(["18:30:05  three", "18:30:05  two"], log.Entries);
    }

    [Fact]
    public void HandsOutACopy()
    {
        var log = new ActivityLog();
        log.Add("one", Now);
        var before = log.Entries;

        log.Add("two", Now);

        Assert.Single(before);
    }
}
