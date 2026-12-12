using Microsoft.Win32;

namespace Cluenaut.Tray.Tests;

/// <summary>Uses its own temporary registry key, never the real Run key.</summary>
public sealed class StartupRegistrationTests : IDisposable
{
    private readonly string _key = @"Software\CluenautTests\" + Guid.NewGuid();

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(@"Software\CluenautTests", throwOnMissingSubKey: false);

    private StartupRegistration Registration(string command = "\"C:\\Games\\Cluenaut.exe\"") =>
        new(_key, "Cluenaut", command);

    [Fact]
    public void IsOffAtFirst()
    {
        Assert.False(Registration().IsEnabled);
    }

    [Fact]
    public void TurnsOnAndOff()
    {
        var registration = Registration();

        registration.Set(true);
        Assert.True(registration.IsEnabled);

        registration.Set(false);
        Assert.False(registration.IsEnabled);
    }

    [Fact]
    public void WritesTheCommandWindowsRuns()
    {
        Registration().Set(true);

        using var key = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("\"C:\\Games\\Cluenaut.exe\"", key.GetValue("Cluenaut"));
    }

    [Fact]
    public void DoesNotCountAValueLeftByAnotherCopy()
    {
        Registration("\"C:\\Old\\Cluenaut.exe\"").Set(true);

        Assert.False(Registration().IsEnabled);
    }

    [Fact]
    public void ReplacesAValueLeftByAnotherCopy()
    {
        Registration("\"C:\\Old\\Cluenaut.exe\"").Set(true);

        Registration().Set(true);

        Assert.True(Registration().IsEnabled);
    }

    [Fact]
    public void TurningOffWithNothingSetIsFine()
    {
        Registration().Set(false);

        Assert.False(Registration().IsEnabled);
    }

    [Fact]
    public void LeavesOtherValuesOfTheKeyAlone()
    {
        using (var key = Registry.CurrentUser.CreateSubKey(_key))
        {
            key.SetValue("Other", "kept");
        }

        var registration = Registration();
        registration.Set(true);
        registration.Set(false);

        using var after = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal("kept", after.GetValue("Other"));
    }
}
