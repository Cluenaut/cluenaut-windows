using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Cluenaut.Capture.Interop;

internal static partial class NativeMethods
{
    [LibraryImport("user32.dll")]
    internal static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll")]
    internal static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    internal static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    internal static unsafe partial int GetWindowText(nint window, char* text, int maxLength);

    [LibraryImport("kernel32.dll")]
    internal static partial SafeProcessHandle OpenProcess(
        uint access,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandle,
        uint processId);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static unsafe partial bool QueryFullProcessImageName(
        SafeProcessHandle process,
        uint flags,
        char* path,
        ref uint length);

    [LibraryImport("dxgi.dll")]
    internal static partial int CreateDXGIFactory1(in Guid iid, out nint factory);

    [LibraryImport("d3d11.dll")]
    internal static partial int D3D11CreateDevice(
        nint adapter,
        int driverType,
        nint software,
        uint flags,
        nint featureLevels,
        uint featureLevelCount,
        uint sdkVersion,
        out nint device,
        out int featureLevel,
        out nint context);

    [LibraryImport("d3d11.dll")]
    internal static partial int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);

    [LibraryImport("combase.dll", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial int WindowsCreateString(string source, int length, out nint hstring);

    [LibraryImport("combase.dll")]
    internal static partial int WindowsDeleteString(nint hstring);

    [LibraryImport("combase.dll")]
    internal static partial int RoGetActivationFactory(nint classId, in Guid iid, out nint factory);
}
