using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using WinRT;

namespace Cluenaut.Capture.Interop;

internal static unsafe class CaptureItemInterop
{
    private const string ClassName = "Windows.Graphics.Capture.GraphicsCaptureItem";

    // Position in the virtual method table of IGraphicsCaptureItemInterop.
    private const int CreateForWindowSlot = 3;

    private static readonly Guid IidInterop = new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
    private static readonly Guid IidCaptureItem = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");

    public static GraphicsCaptureItem CreateForWindow(nint window)
    {
        using var interop = GetActivationFactory();

        var iid = IidCaptureItem;
        nint itemValue;
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)interop.Method(CreateForWindowSlot))(
                interop.Value, window, &iid, &itemValue));

        using var item = new ComPointer(itemValue);

        return MarshalInspectable<GraphicsCaptureItem>.FromAbi(item.Value);
    }

    private static ComPointer GetActivationFactory()
    {
        Marshal.ThrowExceptionForHR(
            NativeMethods.WindowsCreateString(ClassName, ClassName.Length, out var classId));

        try
        {
            Marshal.ThrowExceptionForHR(
                NativeMethods.RoGetActivationFactory(classId, IidInterop, out var factory));

            return new ComPointer(factory);
        }
        finally
        {
            _ = NativeMethods.WindowsDeleteString(classId);
        }
    }
}
