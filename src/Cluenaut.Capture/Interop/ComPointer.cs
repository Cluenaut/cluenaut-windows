using System.Runtime.InteropServices;

namespace Cluenaut.Capture.Interop;

/// <summary>
/// Owns one reference to a COM object. Its methods are called through the virtual method table, by
/// their position in the interface's declaration in the Windows SDK.
/// </summary>
internal sealed unsafe class ComPointer(nint value) : IDisposable
{
    private nint _value = value;

    public nint Value => _value != 0 ? _value : throw new ObjectDisposedException(nameof(ComPointer));

    public void* Method(int slot) => (*(void***)Value)[slot];

    public ComPointer QueryInterface(Guid iid)
    {
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(Value, in iid, out var result));

        return new ComPointer(result);
    }

    public void Dispose()
    {
        if (_value != 0)
        {
            Marshal.Release(_value);
            _value = 0;
        }
    }
}
