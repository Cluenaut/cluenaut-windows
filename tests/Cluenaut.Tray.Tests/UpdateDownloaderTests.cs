using System.Net;
using System.Security.Cryptography;
using System.Text;
using Cluenaut.Tray.Update;

namespace Cluenaut.Tray.Tests;

public sealed class UpdateDownloaderTests : IDisposable
{
    private static readonly Version Version = new(1, 2, 0);
    private static readonly string Name = AppUpdate.SetupName(Version);
    private static readonly byte[] Installer = [1, 2, 3, 4, 5];

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "cluenaut-tests-" + Guid.NewGuid());

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task KeepsAnInstallerWhoseHashMatches()
    {
        var result = await DownloadAsync(new Release());

        Assert.Null(result.Error);
        Assert.Equal(Path.Combine(_folder, Name), result.Installer);
        Assert.Equal(Installer, await File.ReadAllBytesAsync(result.Installer!, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(_folder, "*.part"));
    }

    [Fact]
    public async Task AsksForTheFilesOfTheRelease()
    {
        var release = new Release();

        await DownloadAsync(release);

        Assert.Equal(
            [AppUpdate.ReleaseFile(Version, Name + ".sha256"), AppUpdate.ReleaseFile(Version, Name)],
            release.Requested);
    }

    [Fact]
    public async Task RefusesAnInstallerWhoseHashDiffers()
    {
        var result = await DownloadAsync(new Release { Content = [9, 9, 9] });

        Assert.Null(result.Installer);
        Assert.Equal("The download does not match its checksum.", result.Error);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a checksum")]
    [InlineData("0123456789abcdef  other-file.exe")]
    public async Task RefusesAChecksumFileThatIsNotForTheInstaller(string checksum)
    {
        var result = await DownloadAsync(new Release { Checksum = checksum });

        Assert.Null(result.Installer);
        Assert.Equal("The release has no valid checksum file.", result.Error);
    }

    [Fact]
    public async Task RefusesAHugeChecksumFile()
    {
        var result = await DownloadAsync(new Release { Checksum = new string('a', 10_000) });

        Assert.Null(result.Installer);
        Assert.Equal("The release has no valid checksum file.", result.Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, ".sha256")]
    [InlineData(HttpStatusCode.NotFound, ".exe")]
    [InlineData(HttpStatusCode.InternalServerError, ".exe")]
    public async Task ReportsAnAnswerThatIsNotAFile(HttpStatusCode status, string suffix)
    {
        var result = await DownloadAsync(new Release { Failing = suffix, Status = status });

        Assert.Null(result.Installer);
        Assert.Equal($"The server answered {(int)status} for the download.", result.Error);
        Assert.Empty(Directory.Exists(_folder) ? Directory.GetFiles(_folder) : []);
    }

    [Fact]
    public async Task ReportsAServerThatCannotBeReached()
    {
        var result = await DownloadAsync(new Release { Unreachable = true });

        Assert.Null(result.Installer);
        Assert.Equal("The download could not be reached.", result.Error);
    }

    [Fact]
    public async Task ReplacesAnInstallerLeftByAnEarlierTry()
    {
        Directory.CreateDirectory(_folder);
        await File.WriteAllBytesAsync(Path.Combine(_folder, Name), [7], TestContext.Current.CancellationToken);

        var result = await DownloadAsync(new Release());

        Assert.Equal(Installer, await File.ReadAllBytesAsync(result.Installer!, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task StopsWhenTheAppQuits()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new UpdateDownloader(new HttpClient(new Release()), _folder).DownloadAsync(Version, cancelled.Token));
    }

    [Fact]
    public void CleansUpWhatAnUpdateLeft()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, Name), "x");

        UpdateDownloader.Cleanup(_folder);

        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void CleansUpNothingWithoutAFolder()
    {
        UpdateDownloader.Cleanup(_folder);

        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public void ReadsTheLineOfSha256sum()
    {
        var hash = new string('a', 64);

        Assert.Equal(hash, Sha256Sum.Parse($"{hash}  file.exe\n", "file.exe"));
        Assert.Equal(hash, Sha256Sum.Parse($"{hash.ToUpperInvariant()} *file.exe", "file.exe"));
        Assert.Null(Sha256Sum.Parse($"{hash}  other.exe\n", "file.exe"));
        Assert.Null(Sha256Sum.Parse($"{hash[..63]}  file.exe\n", "file.exe"));
        Assert.Null(Sha256Sum.Parse($"{new string('z', 64)}  file.exe\n", "file.exe"));
    }

    private Task<DownloadResult> DownloadAsync(Release release) =>
        new UpdateDownloader(new HttpClient(release), _folder).DownloadAsync(Version, TestContext.Current.CancellationToken);

    // Answers as the release does, unless told to fail.
    private sealed class Release : HttpMessageHandler
    {
        public byte[] Content { get; init; } = Installer;

        // The text of the checksum file; by default the right one for Installer, not for Content.
        public string? Checksum { get; init; }

        public string? Failing { get; init; }
        public HttpStatusCode Status { get; init; }
        public bool Unreachable { get; init; }

        public List<Uri> Requested { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requested.Add(request.RequestUri!);

            if (Unreachable)
            {
                throw new HttpRequestException("no route");
            }

            var address = request.RequestUri!.AbsoluteUri;

            if (Failing is not null && address.EndsWith(Failing, StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(Status));
            }

            HttpContent body = address.EndsWith(".sha256", StringComparison.Ordinal)
                ? new StringContent(Checksum ?? $"{Convert.ToHexStringLower(SHA256.HashData(Installer))}  {Name}\n", Encoding.UTF8)
                : new ByteArrayContent(Content);

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }
}
