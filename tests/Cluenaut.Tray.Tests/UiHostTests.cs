using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace Cluenaut.Tray.Tests;

public sealed partial class UiHostTests
{
    [Fact]
    public void CreatesAHiddenTopLevelWindowForTheRestartManager()
    {
        using var host = new UiHost(() => { });
        var handle = host.Handle;
        var found = false;

        EnumWindows(
            (window, _) =>
            {
                if (window == handle)
                {
                    found = true;
                    return false;
                }

                return true;
            },
            0);

        Assert.True(found);
        Assert.False(host.Visible);
        Assert.Equal(UiHost.WindowTitle, host.Text);
    }

    [Fact]
    public void AllowsTheRestartManagerToCloseTheProcess()
    {
        var closed = 0;
        using var host = new UiHost(() => closed++);
        var query = new Forms.Message { Msg = UiHost.WmQueryEndSession };

        host.Dispatch(ref query);

        Assert.Equal(1, query.Result);
        Assert.Equal(0, closed);
    }

    [Fact]
    public void ExitsWhenTheSessionEnds()
    {
        var closed = 0;
        using var host = new UiHost(() => closed++);
        var end = new Forms.Message { Msg = UiHost.WmEndSession, WParam = 1 };

        host.Dispatch(ref end);

        Assert.Equal(0, end.Result);
        Assert.Equal(1, closed);
    }

    [Fact]
    public void StaysOpenWhenTheSessionEndIsCancelled()
    {
        var closed = 0;
        using var host = new UiHost(() => closed++);
        var cancelled = new Forms.Message { Msg = UiHost.WmEndSession, WParam = 0 };

        host.Dispatch(ref cancelled);

        Assert.Equal(0, closed);
    }

    [Fact]
    public void ExitsWhenAskedToClose()
    {
        var closed = 0;
        using var host = new UiHost(() => closed++);
        var close = new Forms.Message { Msg = UiHost.WmClose };

        host.Dispatch(ref close);

        Assert.Equal(0, close.Result);
        Assert.Equal(1, closed);
    }

    private delegate bool EnumWindowsProc(nint window, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);
}
