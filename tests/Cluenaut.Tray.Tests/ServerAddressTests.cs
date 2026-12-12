using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.Tests;

public sealed class ServerAddressTests
{
    [Fact]
    public void IsTheServerOfTheSpecificationUnlessTheBuildSaysOtherwise()
    {
        Assert.Equal(new Uri("https://cluenaut.com"), ServerAddress.FromBuild());
    }

    [Theory]
    [InlineData("https://example.test")]
    [InlineData("http://localhost:8050")]
    [InlineData("http://127.0.0.1:8050")]
    public void AcceptsHttpsAndThisPc(string address)
    {
        Assert.Equal(new Uri(address), ServerAddress.Parse(address));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("example.test")]
    [InlineData("http://example.test")]
    [InlineData("http://192.168.1.10")]
    [InlineData("ftp://localhost")]
    public void RefusesAnAddressThatWouldExposeTheToken(string? address)
    {
        Assert.Throws<InvalidOperationException>(() => ServerAddress.Parse(address));
    }
}
