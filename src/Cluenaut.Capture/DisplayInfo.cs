using System.Runtime.InteropServices;
using Cluenaut.Capture.Interop;

namespace Cluenaut.Capture;

/// <summary>What Windows reports about a monitor.</summary>
/// <param name="DeviceName">The name of the monitor's output, such as <c>\\.\DISPLAY1</c>.</param>
/// <param name="ColorSpace">The <c>DXGI_COLOR_SPACE_TYPE</c> of the output.</param>
/// <param name="BitsPerColor">The bits per colour channel of the output.</param>
/// <param name="MaxLuminance">The peak brightness in nits, 0 if unknown.</param>
public sealed record DisplayInfo(string DeviceName, int ColorSpace, int BitsPerColor, float MaxLuminance)
{
    // DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020, which an output uses when HDR is on.
    private const int Hdr10ColorSpace = 12;
    private const uint MonitorDefaultToNearest = 2;
    private const int ErrorNotFound = unchecked((int)0x887A0002);

    // Positions in the virtual method tables.
    private const int FactoryEnumAdapters1 = 12;
    private const int AdapterEnumOutputs = 7;
    private const int OutputGetDesc1 = 27;

    private static readonly Guid IidFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private static readonly Guid IidOutput6 = new("068346e8-aaec-4b84-add7-137f513f77a1");

    public bool IsHdr => ColorSpace == Hdr10ColorSpace;

    /// <summary>The monitor showing most of a window.</summary>
    public static unsafe DisplayInfo ForWindow(nint window)
    {
        var monitor = NativeMethods.MonitorFromWindow(window, MonitorDefaultToNearest);

        // A new factory each time, because a factory keeps the state found when it was created.
        Marshal.ThrowExceptionForHR(NativeMethods.CreateDXGIFactory1(IidFactory1, out var factoryValue));
        using var factory = new ComPointer(factoryValue);

        for (uint adapterIndex = 0; ; adapterIndex++)
        {
            using var adapter = Enumerate(factory, FactoryEnumAdapters1, adapterIndex);

            if (adapter is null)
            {
                break;
            }

            for (uint outputIndex = 0; ; outputIndex++)
            {
                using var output = Enumerate(adapter, AdapterEnumOutputs, outputIndex);

                if (output is null)
                {
                    break;
                }

                using var output6 = output.QueryInterface(IidOutput6);

                OutputDescription description;
                Marshal.ThrowExceptionForHR(
                    ((delegate* unmanaged[Stdcall]<nint, OutputDescription*, int>)output6.Method(OutputGetDesc1))(
                        output6.Value, &description));

                if (description.Monitor == monitor)
                {
                    return new DisplayInfo(
                        new string(description.DeviceName),
                        description.ColorSpace,
                        (int)description.BitsPerColor,
                        description.MaxLuminance);
                }
            }
        }

        throw new CaptureException("Windows reports no output for the window's monitor.");
    }

    private static unsafe ComPointer? Enumerate(ComPointer parent, int slot, uint index)
    {
        nint child;
        var result = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)parent.Method(slot))(
            parent.Value, index, &child);

        if (result == ErrorNotFound)
        {
            return null;
        }

        Marshal.ThrowExceptionForHR(result);

        return new ComPointer(child);
    }

    // DXGI_OUTPUT_DESC1
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct OutputDescription
    {
        public fixed char DeviceName[32];
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int AttachedToDesktop;
        public int Rotation;
        public nint Monitor;
        public uint BitsPerColor;
        public int ColorSpace;
        public fixed float RedPrimary[2];
        public fixed float GreenPrimary[2];
        public fixed float BluePrimary[2];
        public fixed float WhitePoint[2];
        public float MinLuminance;
        public float MaxLuminance;
        public float MaxFullFrameLuminance;
    }
}
