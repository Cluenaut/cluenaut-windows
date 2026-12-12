using System.IO.Pipes;
using System.Text;

namespace Cluenaut.Shared;

/// <summary>The window process's end of the link to the tray process.</summary>
public sealed class TrayClient : IDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly StreamWriter _writer;
    private readonly object _writing = new();
    private readonly CancellationTokenSource _stopping = new();

    private TrayClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
        _writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
    }

    /// <summary>Raised on a pool thread with each status the tray sends, the first one at once.</summary>
    public event Action<TrayStatus>? StatusReceived;

    /// <summary>Raised on a pool thread when the tray process is gone: the window has nothing left to show.</summary>
    public event Action? Disconnected;

    /// <exception cref="TimeoutException">No tray process answered in time.</exception>
    public static async Task<TrayClient> ConnectAsync(string pipeName, TimeSpan timeout, CancellationToken cancel)
    {
        var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        try
        {
            await pipe.ConnectAsync(timeout, cancel);
        }
        catch
        {
            await pipe.DisposeAsync();

            throw;
        }

        var client = new TrayClient(pipe);
        _ = Task.Run(client.ReadAsync);

        return client;
    }

    /// <summary>Tells the tray process what the user asked. A lost link is not an error: the window closes.</summary>
    public void Send(WindowCommand command)
    {
        try
        {
            lock (_writing)
            {
                _writer.WriteLine(TrayLink.Encode(command));
            }
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public void Dispose()
    {
        _stopping.Cancel();
        _pipe.Dispose();
        _stopping.Dispose();
    }

    private async Task ReadAsync()
    {
        try
        {
            using var reader = new StreamReader(_pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);

            while (await reader.ReadLineAsync(_stopping.Token) is { } line)
            {
                if (TrayLink.DecodeStatus(line) is { } status)
                {
                    StatusReceived?.Invoke(status);
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
        }

        if (!_stopping.IsCancellationRequested)
        {
            Disconnected?.Invoke();
        }
    }
}
