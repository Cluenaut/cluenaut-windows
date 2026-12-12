using Cluenaut.Shared;

namespace Cluenaut.Tray.Tests;

public sealed class TrayLinkTests : IAsyncDisposable
{
    private readonly string _pipe = "Cluenaut.Tests." + Guid.NewGuid();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<WindowCommand> _commands = [];
    private TrayStatus _status = new() { Account = "first" };
    private readonly TrayServer _server;
    private readonly Task _running;

    public TrayLinkTests()
    {
        _server = new TrayServer(_pipe, () => _status, command => { lock (_commands) { _commands.Add(command); } });
        _running = _server.RunAsync(_stop.Token);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await _running;
        _stop.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<TrayClient> Connect() => TrayClient.ConnectAsync(_pipe, TimeSpan.FromSeconds(5), Token);

    private static async Task<T> Within<T>(Task<T> task) => await task.WaitAsync(TimeSpan.FromSeconds(5), Token);

    private List<WindowCommand> Commands()
    {
        lock (_commands)
        {
            return [.. _commands];
        }
    }

    private async Task WaitForCommands(int count)
    {
        for (var i = 0; i < 100 && Commands().Count < count; i++)
        {
            await Task.Delay(50, Token);
        }
    }

    [Fact]
    public void CarriesWhetherUpdateNowIsOnOfferAndTheCommand()
    {
        Assert.True(TrayLink.DecodeStatus(TrayLink.Encode(new TrayStatus { CanUpdate = true }))!.CanUpdate);
        Assert.False(TrayLink.DecodeStatus(TrayLink.Encode(new TrayStatus()))!.CanUpdate);
        Assert.Equal(
            new WindowCommand(CommandKind.UpdateNow),
            TrayLink.DecodeCommand(TrayLink.Encode(new WindowCommand(CommandKind.UpdateNow))));
    }

    [Fact]
    public async Task SendsTheStatusAtOnce()
    {
        var received = new TaskCompletionSource<TrayStatus>();
        using var client = await Connect();
        client.StatusReceived += status => received.TrySetResult(status);

        // The first status may have arrived before the handler: ask for another.
        _server.Publish();

        Assert.Equal("first", (await Within(received.Task)).Account);
    }

    [Fact]
    public async Task SendsEachChangeOfStatus()
    {
        var received = new TaskCompletionSource<TrayStatus>();
        using var client = await Connect();
        client.StatusReceived += status =>
        {
            if (status.Account == "second")
            {
                received.TrySetResult(status);
            }
        };

        _status = new TrayStatus
        {
            Account = "second",
            Hotkey = new HotkeyChord(0x53, KeyModifiers.Control),
            Uploads = ["Uploaded: 1"],
            SignIn = SignInState.SignedIn,
        };
        _server.Publish();

        var status = await Within(received.Task);
        Assert.Equal(new HotkeyChord(0x53, KeyModifiers.Control), status.Hotkey);
        Assert.Equal(["Uploaded: 1"], status.Uploads);
        Assert.Equal(SignInState.SignedIn, status.SignIn);
    }

    [Fact]
    public async Task PassesOnTheCommands()
    {
        using var client = await Connect();

        client.Send(new WindowCommand(CommandKind.SetHotkey, new HotkeyChord(0x7A)));
        client.Send(new WindowCommand(CommandKind.SignIn));
        client.Send(new WindowCommand(CommandKind.Quit));
        await WaitForCommands(3);

        Assert.Equal(
            [
                new WindowCommand(CommandKind.SetHotkey, new HotkeyChord(0x7A)),
                new WindowCommand(CommandKind.SignIn),
                new WindowCommand(CommandKind.Quit),
            ],
            Commands());
    }

    [Fact]
    public async Task EndsARecordingWhenTheWindowIsGone()
    {
        var client = await Connect();
        client.Send(new WindowCommand(CommandKind.SetRecording, Flag: true));
        await WaitForCommands(1);

        // A closed or crashed window cannot say it stopped.
        client.Dispose();
        await WaitForCommands(2);

        Assert.Equal(new WindowCommand(CommandKind.SetRecording, Flag: false), Commands()[^1]);
    }

    [Fact]
    public async Task ServesTheNextWindowAfterTheFirst()
    {
        (await Connect()).Dispose();

        var received = new TaskCompletionSource<TrayStatus>();
        using var second = await Connect();
        second.StatusReceived += status => received.TrySetResult(status);
        _server.Publish();

        Assert.Equal("first", (await Within(received.Task)).Account);
    }

    [Fact]
    public async Task TellsTheWindowWhenTheTrayIsGone()
    {
        var gone = new TaskCompletionSource();
        using var client = await Connect();
        client.Disconnected += () => gone.TrySetResult();

        await _stop.CancelAsync();
        await _running;

        await gone.Task.WaitAsync(TimeSpan.FromSeconds(5), Token);
    }

    [Fact]
    public async Task KnowsWhetherAWindowIsConnected()
    {
        Assert.False(_server.HasWindow);

        using var client = await Connect();
        for (var i = 0; i < 100 && !_server.HasWindow; i++)
        {
            await Task.Delay(50, Token);
        }

        Assert.True(_server.HasWindow);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{\"Kind\": 99}")]
    [InlineData("[1]")]
    public void IgnoresALineThatIsNotACommand(string line)
    {
        Assert.Null(TrayLink.DecodeCommand(line));
    }

    [Fact]
    public void IgnoresALineThatIsNotAStatus()
    {
        Assert.Null(TrayLink.DecodeStatus("not json"));
    }

    [Fact]
    public void NamesThePipeAfterTheUser()
    {
        Assert.EndsWith(Environment.UserName, TrayLink.PipeName);
    }
}
