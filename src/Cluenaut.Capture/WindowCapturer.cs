using Cluenaut.Capture.Interop;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;

namespace Cluenaut.Capture;

/// <summary>
/// Takes a screenshot of one window with Windows.Graphics.Capture. Call it only when the user presses
/// the capture hotkey.
/// </summary>
public static class WindowCapturer
{
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(2);

    /// <summary>The window the user is using, or 0 if there is none.</summary>
    public static nint ForegroundWindow() => NativeMethods.GetForegroundWindow();

    public static async Task<CapturedFrame> CaptureAsync(nint window)
    {
        if (!GraphicsCaptureSession.IsSupported())
        {
            throw new CaptureException("This version of Windows cannot capture windows.");
        }

        try
        {
            var display = DisplayInfo.ForWindow(window);
            var item = CaptureItemInterop.CreateForWindow(window);
            using var device = new Direct3DDevice();

            var size = item.Size;
            var (frame, contentSize) = await CaptureOnceAsync(device, item, display, size);

            // The window grew since its size was read, so the frame is cut off: take it again.
            if (contentSize.Width > size.Width || contentSize.Height > size.Height)
            {
                (frame, _) = await CaptureOnceAsync(device, item, display, contentSize);
            }

            return frame;
        }
        catch (Exception e) when (e is not CaptureException)
        {
            throw new CaptureException($"The window could not be captured: {e.Message}", e);
        }
    }

    private static async Task<(CapturedFrame Frame, SizeInt32 ContentSize)> CaptureOnceAsync(
        Direct3DDevice device,
        GraphicsCaptureItem item,
        DisplayInfo display,
        SizeInt32 size)
    {
        // An HDR monitor needs the wider range of floating point pixels.
        var (format, pixelFormat, bytesPerPixel) = display.IsHdr
            ? (FramePixelFormat.RgbaFloat16, DirectXPixelFormat.R16G16B16A16Float, 8)
            : (FramePixelFormat.Bgra8, DirectXPixelFormat.B8G8R8A8UIntNormalized, 4);

        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device.WinRTDevice, pixelFormat, 1, size);
        using var session = pool.CreateCaptureSession(item);

        // Older versions of Windows cannot leave the mouse pointer out.
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
        {
            session.IsCursorCaptureEnabled = false;
        }

        var arrival = new TaskCompletionSource<Direct3D11CaptureFrame>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        pool.FrameArrived += (sender, _) =>
        {
            var next = sender.TryGetNextFrame();

            if (next is not null && !arrival.TrySetResult(next))
            {
                next.Dispose();
            }
        };

        session.StartCapture();

        Direct3D11CaptureFrame captured;

        try
        {
            captured = await arrival.Task.WaitAsync(FrameTimeout);
        }
        catch (TimeoutException e)
        {
            throw new CaptureException("The window sent no image. Is it minimised?", e);
        }

        using (captured)
        {
            var contentSize = captured.ContentSize;
            var width = Math.Min(contentSize.Width, size.Width);
            var height = Math.Min(contentSize.Height, size.Height);
            var pixels = device.ReadPixels(captured.Surface, width, height, bytesPerPixel);

            return (new CapturedFrame(width, height, format, pixels, display), contentSize);
        }
    }
}
