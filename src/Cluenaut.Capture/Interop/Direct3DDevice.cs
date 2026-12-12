using System.Runtime.InteropServices;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Cluenaut.Capture.Interop;

/// <summary>
/// A Direct3D 11 device, as the capture API takes it, able to copy a captured surface to memory.
/// </summary>
internal sealed unsafe class Direct3DDevice : IDisposable
{
    private const int DriverTypeHardware = 1;
    private const uint CreateDeviceBgraSupport = 0x20;
    private const uint SdkVersion = 7;
    private const uint UsageStaging = 3;
    private const uint CpuAccessRead = 0x20000;
    private const int MapRead = 1;

    // Positions in the virtual method tables.
    private const int DeviceCreateTexture2D = 5;
    private const int ContextMap = 14;
    private const int ContextUnmap = 15;
    private const int ContextCopyResource = 47;
    private const int TextureGetDesc = 10;
    private const int DxgiAccessGetInterface = 3;

    private static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid IidTexture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    private static readonly Guid IidDxgiInterfaceAccess = new("a9b3d012-3df2-4ee3-b8d1-8695f457d3c1");

    private readonly ComPointer _device;
    private readonly ComPointer _context;

    public Direct3DDevice()
    {
        Marshal.ThrowExceptionForHR(NativeMethods.D3D11CreateDevice(
            0, DriverTypeHardware, 0, CreateDeviceBgraSupport, 0, 0, SdkVersion,
            out var device, out _, out var context));

        _device = new ComPointer(device);
        _context = new ComPointer(context);

        using var dxgiDevice = _device.QueryInterface(IidDxgiDevice);
        Marshal.ThrowExceptionForHR(
            NativeMethods.CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice.Value, out var graphicsDevice));

        using var inspectable = new ComPointer(graphicsDevice);
        WinRTDevice = MarshalInterface<IDirect3DDevice>.FromAbi(inspectable.Value);
    }

    public IDirect3DDevice WinRTDevice { get; }

    /// <summary>
    /// Copies the top left <paramref name="width"/> × <paramref name="height"/> pixels of a surface,
    /// without padding between the rows.
    /// </summary>
    public byte[] ReadPixels(IDirect3DSurface surface, int width, int height, int bytesPerPixel)
    {
        using var texture = GetTexture(surface);

        TextureDescription description;
        ((delegate* unmanaged[Stdcall]<nint, TextureDescription*, void>)texture.Method(TextureGetDesc))(
            texture.Value, &description);

        if (width > description.Width || height > description.Height)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "The surface is smaller than the requested area.");
        }

        description.MipLevels = 1;
        description.ArraySize = 1;
        description.Usage = UsageStaging;
        description.BindFlags = 0;
        description.CpuAccessFlags = CpuAccessRead;
        description.MiscFlags = 0;

        nint stagingValue;
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<nint, TextureDescription*, nint, nint*, int>)
                _device.Method(DeviceCreateTexture2D))(_device.Value, &description, 0, &stagingValue));

        using var staging = new ComPointer(stagingValue);

        ((delegate* unmanaged[Stdcall]<nint, nint, nint, void>)_context.Method(ContextCopyResource))(
            _context.Value, staging.Value, texture.Value);

        MappedSubresource mapped;
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, int, uint, MappedSubresource*, int>)
                _context.Method(ContextMap))(_context.Value, staging.Value, 0, MapRead, 0, &mapped));

        try
        {
            var rowLength = checked(width * bytesPerPixel);
            var pixels = new byte[checked(rowLength * height)];

            for (var y = 0; y < height; y++)
            {
                var row = new ReadOnlySpan<byte>((byte*)mapped.Data + (long)y * mapped.RowPitch, rowLength);
                row.CopyTo(pixels.AsSpan(y * rowLength));
            }

            return pixels;
        }
        finally
        {
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)_context.Method(ContextUnmap))(
                _context.Value, staging.Value, 0);
        }
    }

    public void Dispose()
    {
        WinRTDevice.Dispose();
        _context.Dispose();
        _device.Dispose();
    }

    private static ComPointer GetTexture(IDirect3DSurface surface)
    {
        using var surfacePointer = new ComPointer(MarshalInterface<IDirect3DSurface>.FromManaged(surface));
        using var access = surfacePointer.QueryInterface(IidDxgiInterfaceAccess);

        var iid = IidTexture2D;
        nint texture;
        Marshal.ThrowExceptionForHR(
            ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)access.Method(DxgiAccessGetInterface))(
                access.Value, &iid, &texture));

        return new ComPointer(texture);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDescription
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public int Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MappedSubresource
    {
        public nint Data;
        public uint RowPitch;
        public uint DepthPitch;
    }
}
