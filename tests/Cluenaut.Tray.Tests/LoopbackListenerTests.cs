using System.Net;
using System.Net.Http;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

public sealed class LoopbackListenerTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private static async Task<HttpStatusCode> GetAsync(string address)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(address, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    [Fact]
    public void ListensOnLoopbackFromPort1024()
    {
        using var listener = LoopbackListener.Start();

        Assert.True(listener.Port >= 1024);
        Assert.Equal($"http://127.0.0.1:{listener.Port}/callback", listener.RedirectUri);
    }

    [Fact]
    public async Task ReturnsTheCodeOfTheBrowser()
    {
        using var listener = LoopbackListener.Start();
        var waiting = listener.WaitAsync("s", Limit, TestContext.Current.CancellationToken);

        var status = await GetAsync($"{listener.RedirectUri}?code=c&state=s");
        var result = await waiting;

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(CallbackKind.Code, result.Kind);
        Assert.Equal("c", result.Code);
    }

    [Fact]
    public async Task ReturnsARefusal()
    {
        using var listener = LoopbackListener.Start();
        var waiting = listener.WaitAsync("s", Limit, TestContext.Current.CancellationToken);

        await GetAsync($"{listener.RedirectUri}?error=access_denied&state=s");

        Assert.Equal(CallbackKind.Denied, (await waiting).Kind);
    }

    [Fact]
    public async Task IgnoresARequestWithAnotherStateAndKeepsWaiting()
    {
        using var listener = LoopbackListener.Start();
        var waiting = listener.WaitAsync("s", Limit, TestContext.Current.CancellationToken);

        var wrong = await GetAsync($"{listener.RedirectUri}?code=evil&state=other");
        var elsewhere = await GetAsync($"http://127.0.0.1:{listener.Port}/other?code=evil&state=s");

        Assert.Equal(HttpStatusCode.BadRequest, wrong);
        Assert.Equal(HttpStatusCode.NotFound, elsewhere);
        Assert.False(waiting.IsCompleted);

        await GetAsync($"{listener.RedirectUri}?code=good&state=s");

        Assert.Equal("good", (await waiting).Code);
    }

    [Fact]
    public async Task StopsWaitingWhenTimeIsUp()
    {
        using var listener = LoopbackListener.Start();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => listener.WaitAsync("s", TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task StopsWaitingWhenCancelled()
    {
        using var listener = LoopbackListener.Start();
        using var cancelled = new CancellationTokenSource();
        var waiting = listener.WaitAsync("s", Limit, cancelled.Token);

        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }
}
