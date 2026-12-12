using Cluenaut.Shared;
using Microsoft.UI.Xaml;

namespace Cluenaut.Window;

/// <summary>
/// The window process: it connects to the tray process, shows the window, and exits when the window
/// closes or the tray process is gone.
/// </summary>
public partial class App : Application
{
    private TrayClient? _client;
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _client = await TrayClient.ConnectAsync(TrayLink.PipeName, TimeSpan.FromSeconds(5), CancellationToken.None);
        }
        catch (Exception e) when (e is TimeoutException or IOException)
        {
            // Nothing to show without the tray process.
            Exit();

            return;
        }

        _window = new MainWindow(_client);
        _window.Closed += (_, _) =>
        {
            _client.Dispose();
            Exit();
        };

        var queue = _window.DispatcherQueue;
        _client.StatusReceived += status => queue.TryEnqueue(() => _window.Show(status));
        _client.Disconnected += () => queue.TryEnqueue(_window.Close);

        _window.Activate();
    }
}
