using System.Text;
using Cluenaut.Tray.SignIn;

namespace Cluenaut.Tray.Tests;

/// <summary>Uses its own temporary folder, never the real token.</summary>
public sealed class DeviceTokenStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());

    private DeviceTokenStore Store => new(Path.Combine(_folder, "device-token"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void HoldsNoTokenAtFirst()
    {
        Assert.Null(Store.Read());
        Assert.False(Store.IsSignedIn);
    }

    [Fact]
    public void ReadsBackWhatItSaved()
    {
        Store.Save("gc_abc123");

        Assert.Equal("gc_abc123", Store.Read());
        Assert.True(Store.IsSignedIn);
    }

    [Fact]
    public void WritesTheTokenEncrypted()
    {
        Store.Save("gc_abc123");

        var content = File.ReadAllBytes(Store.Path);

        Assert.DoesNotContain("gc_abc123", Encoding.UTF8.GetString(content));
        Assert.DoesNotContain("gc_abc123", Encoding.Unicode.GetString(content));
    }

    [Fact]
    public void ReplacesAnEarlierToken()
    {
        Store.Save("gc_first");
        Store.Save("gc_second");

        Assert.Equal("gc_second", Store.Read());
        Assert.Equal([Store.Path], Directory.GetFiles(_folder));
    }

    [Fact]
    public void DeletesTheTokenAndToleratesItsAbsence()
    {
        Store.Save("gc_abc123");

        Store.Delete();
        Store.Delete();

        Assert.Null(Store.Read());
    }

    [Theory]
    [InlineData("")]
    [InlineData("two words")]
    [InlineData("naïve")]
    [InlineData("two\nlines")]
    public void RefusesATokenThatCannotBeSent(string token)
    {
        Assert.Throws<ArgumentException>(() => Store.Save(token));
        Assert.False(File.Exists(Store.Path));
    }

    [Fact]
    public void HoldsNoTokenWhenTheFileIsNotDpapiData()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Store.Path, "gc_plain_text");

        Assert.Null(Store.Read());
    }
}
