using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using WinRT;

namespace Cluenaut.Window;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // A second window would show the same thing twice: the tray brings the first one forward instead.
        using var single = new Mutex(initiallyOwned: true, @"Local\Cluenaut.Window", out var isOnlyCopy);

        if (!isOnlyCopy)
        {
            return;
        }

        ComWrappersSupport.InitializeComWrappers();

        Application.Start(parameters =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));

            _ = new App();
        });
    }
}
