using System.Security.Cryptography;
using System.Text;

namespace Cluenaut.Tray.Update;

/// <summary>What a download ended with: the checked installer, or the reason there is none, in a sentence.</summary>
internal sealed record DownloadResult(string? Installer, string? Error);

/// <summary>
/// Fetches the installer of a release and its SHA-256 file, and checks the one against the other before anything
/// can run it. The hash comes from the same release, so it catches a damaged download and nothing more.
/// </summary>
/// <param name="client">Made by <see cref="CreateClient"/>, except in tests.</param>
/// <param name="folder">Where the installer is kept until it runs; made if missing.</param>
internal sealed class UpdateDownloader(HttpClient client, string folder)
{
    // The installer is some 14 MB; far more than that is not ours.
    private const long MaxInstallerBytes = 200L * 1024 * 1024;
    private const int MaxHashFileBytes = 4096;

    public static string DefaultFolder => Path.Combine(Path.GetTempPath(), "Cluenaut-update");

    /// <summary>
    /// A client that follows redirects, as GitHub's downloads need: they leave for another host. The token of the
    /// account is never sent with it.
    /// </summary>
    public static HttpClient CreateClient(Version version)
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            UseCookies = false,
        })
        {
            Timeout = TimeSpan.FromMinutes(10),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Cluenaut/{version.ToString(3)}");

        return client;
    }

    /// <summary>Deletes what an earlier update left. A file the installer still runs from stays until a later start.</summary>
    public static void Cleanup(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <exception cref="OperationCanceledException">The app is quitting.</exception>
    public async Task<DownloadResult> DownloadAsync(Version version, CancellationToken cancellationToken)
    {
        var name = AppUpdate.SetupName(version);
        var partial = Path.Combine(folder, name + ".part");

        try
        {
            var expected = await FetchHashAsync(version, name, cancellationToken);

            if (expected is null)
            {
                return new DownloadResult(null, "The release has no valid checksum file.");
            }

            Directory.CreateDirectory(folder);
            var actual = await FetchInstallerAsync(AppUpdate.ReleaseFile(version, name), partial, cancellationToken);

            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                return new DownloadResult(null, "The download does not match its checksum.");
            }

            var installer = Path.Combine(folder, name);
            File.Move(partial, installer, overwrite: true);

            return new DownloadResult(installer, null);
        }
        catch (DownloadRefused refused)
        {
            return new DownloadResult(null, refused.Message);
        }
        catch (HttpRequestException)
        {
            return new DownloadResult(null, "The download could not be reached.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new DownloadResult(null, "The download took too long.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new DownloadResult(null, $"The download could not be saved: {e.Message}");
        }
        finally
        {
            TryDelete(partial);
        }
    }

    private async Task<string?> FetchHashAsync(Version version, string name, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(
            AppUpdate.ReleaseFile(version, name + ".sha256"),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        EnsureOk(response);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaxHashFileBytes + 1];
        var length = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);

        return length > MaxHashFileBytes ? null : Sha256Sum.Parse(Encoding.UTF8.GetString(buffer, 0, length), name);
    }

    // Returns the hash of what it wrote, in lower-case hexadecimal.
    private async Task<string> FetchInstallerAsync(Uri address, string path, CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        EnsureOk(response);

        if (response.Content.Headers.ContentLength > MaxInstallerBytes)
        {
            throw new DownloadRefused("The installer is larger than expected.");
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        long total = 0;

        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            int read;

            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;

                if (total > MaxInstallerBytes)
                {
                    throw new DownloadRefused("The installer is larger than expected.");
                }

                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static void EnsureOk(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new DownloadRefused($"The server answered {(int)response.StatusCode} for the download.");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed class DownloadRefused(string message) : Exception(message);
}

/// <summary>The checksum files that <c>sha256sum</c> writes and reads: <c>hash</c>, two spaces, the file name.</summary>
internal static class Sha256Sum
{
    /// <returns>The hash in lower case, or null if the first line is not one for <paramref name="fileName"/>.</returns>
    public static string? Parse(string text, string fileName)
    {
        var line = text.Split('\n', 2)[0].Trim();
        var split = line.IndexOf(' ');

        if (split != 64)
        {
            return null;
        }

        var hash = line[..64].ToLowerInvariant();
        var name = line[64..].TrimStart(' ', '*');

        return name == fileName && hash.All(char.IsAsciiHexDigitLower) ? hash : null;
    }
}
