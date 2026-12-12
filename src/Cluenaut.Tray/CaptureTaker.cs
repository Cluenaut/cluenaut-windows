using System.Runtime;
using Cluenaut.Capture;
using Cluenaut.Capture.Compression;
using Cluenaut.Capture.Conversion;
using Cluenaut.Capture.Programs;

namespace Cluenaut.Tray;

/// <summary>Takes a capture of a window. Use it only when the user presses the hotkey.</summary>
/// <param name="taken">Called once the screenshot is taken, before the longer work of compressing it.</param>
/// <param name="options">The upload options to compress with, read for each capture.</param>
/// <param name="maxHeight">The height to scale captures down to, or null for Original. Read for each capture.</param>
internal sealed class CaptureTaker(Action taken, Func<UploadOptions> options, Func<int?> maxHeight) : IDisposable
{
    // One image at a time, so that quick presses don't take several processor cores from the game.
    private readonly SemaphoreSlim _compression = new(1);

    private int _inProgress;

    /// <summary>The number of captures being taken or compressed.</summary>
    public int InProgress => Volatile.Read(ref _inProgress);

    /// <exception cref="CaptureException">The screenshot could not be taken or compressed.</exception>
    public async Task<PendingCapture> TakeAsync(nint window)
    {
        if (window == 0)
        {
            throw new CaptureException("There is no foreground window.");
        }

        Interlocked.Increment(ref _inProgress);

        try
        {
            return await TakeAndCompressAsync(window);
        }
        finally
        {
            if (Interlocked.Decrement(ref _inProgress) == 0)
            {
                _ = Task.Run(ReleaseMemory);
            }
        }
    }

    public void Dispose() => _compression.Dispose();

    private async Task<PendingCapture> TakeAndCompressAsync(nint window)
    {
        var capturedAt = DateTimeOffset.Now;
        // Read first, while the window is certainly still there.
        var program = ProgramDetails.ForWindow(window);

        // Away from the thread that listens for the hotkey.
        var frame = await Task.Run(() => WindowCapturer.CaptureAsync(window));
        taken();

        await _compression.WaitAsync();

        try
        {
            var image = await Task.Run(
                () => WebpCompressor.Compress(SdrConverter.Convert(frame), options(), maxHeight()));

            return new PendingCapture(Guid.CreateVersion7(), capturedAt, program, image);
        }
        finally
        {
            _compression.Release();
        }
    }

    /// <summary>
    /// Gives back to Windows the large buffers that a capture used. Left alone, .NET keeps them while
    /// the app sits idle.
    /// </summary>
    private static void ReleaseMemory()
    {
        // The first collection finds the capture API's objects, whose finalizers free their memory.
        GC.Collect();
        GC.WaitForPendingFinalizers();

        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
