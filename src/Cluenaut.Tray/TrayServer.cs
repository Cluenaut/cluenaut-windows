using System.IO.Pipes;
using System.Text;
using Cluenaut.Shared;

namespace Cluenaut.Tray;

/// <summary>
/// The tray process's end of the link to the window process: one window at a time, only for the same user.
/// It sends the status when a window connects and whenever <see cref="Publish"/> is called, and passes on
/// the commands the window sends.
/// </summary>
internal sealed class TrayServer
{
    private readonly string _pipeName;
    private readonly Func<TrayStatus> _status;
    private readonly Action<WindowCommand> _command;
    private readonly Action? _connected;
    private readonly object _writing = new();
    private StreamWriter? _writer;

    /// <param name="status">Takes the current status; called on any thread.</param>
    /// <param name="command">Receives each command; called on a pool thread.</param>
    /// <param name="connected">Called on a pool thread each time a window connects, for fresh data.</param>
    public TrayServer(string pipeName, Func<TrayStatus> status, Action<WindowCommand> command, Action? connected = null)
    {
        _pipeName = pipeName;
        _status = status;
        _command = command;
        _connected = connected;
    }

    /// <summary>Whether a window is connected.</summary>
    public bool HasWindow
    {
        get
        {
            lock (_writing)
            {
                return _writer is not null;
            }
        }
    }

    /// <summary>Sends the current status to the window, if there is one.</summary>
    public void Publish()
    {
        lock (_writing)
        {
            if (_writer is null)
            {
                return;
            }

            try
            {
                _writer.WriteLine(TrayLink.Encode(_status()));
            }
            catch (IOException)
            {
                // The window went away; its reader notices and ends the session.
            }
        }
    }

    /// <summary>Serves windows one after the other until cancelled.</summary>
    public async Task RunAsync(CancellationToken cancel)
    {
        while (!cancel.IsCancellationRequested)
        {
            try
            {
                await ServeOneAsync(cancel);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
                // A window that broke the pipe: wait for the next one.
            }
        }
    }

    private async Task ServeOneAsync(CancellationToken cancel)
    {
        await using var pipe = new NamedPipeServerStream(
            _pipeName,
            PipeDirection.InOut,
            1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

        await pipe.WaitForConnectionAsync(cancel);

        var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };

        lock (_writing)
        {
            _writer = writer;
        }

        Publish();
        _connected?.Invoke();

        try
        {
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, leaveOpen: true);

            while (await reader.ReadLineAsync(cancel) is { } line)
            {
                if (TrayLink.DecodeCommand(line) is { } command)
                {
                    _command(command);
                }
            }
        }
        finally
        {
            lock (_writing)
            {
                _writer = null;
            }

            // A window that is gone can no longer be recording a key: the hotkey must work again.
            _command(new WindowCommand(CommandKind.SetRecording, Flag: false));
        }
    }
}
