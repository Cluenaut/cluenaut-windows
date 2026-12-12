using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Cluenaut.Tray.SignIn;

/// <summary>
/// The device token, encrypted with DPAPI in a file. The token is a secret: it is never logged.
/// </summary>
internal sealed class DeviceTokenStore(string path)
{
    // A second input to the key, so that another program of the user doesn't read the token by
    // calling DPAPI without it. It is no secret: DPAPI remains the protection.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Cluenaut device token");

    public static DeviceTokenStore Default { get; } = new(System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Cluenaut",
        "device-token"));

    public string Path { get; } = path;

    /// <summary>
    /// The token if the text can go in a header, otherwise null. Anything else is refused here, because the
    /// error about a bad header would quote it.
    /// </summary>
    public static string? Acceptable(string? token) =>
        !string.IsNullOrEmpty(token) && token.All(character => character is > ' ' and <= '~') ? token : null;

    public bool IsSignedIn => Read() is not null;

    /// <summary>
    /// The token, or null if there is none or the file cannot be decrypted (another user or PC, or damaged).
    /// </summary>
    public string? Read()
    {
        try
        {
            var protectedBytes = File.ReadAllBytes(Path);
            var bytes = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);

            return Acceptable(Encoding.UTF8.GetString(bytes));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }

    /// <exception cref="ArgumentException">The token cannot be sent in a header.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    public void Save(string token)
    {
        if (Acceptable(token) is null)
        {
            throw new ArgumentException("The token cannot be sent in a header.", nameof(token));
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);

        // A failure never leaves half a token.
        AtomicFile.WriteAllBytes(
            Path,
            ProtectedData.Protect(Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser));
    }

    /// <exception cref="IOException">The file cannot be deleted.</exception>
    public void Delete() => File.Delete(Path);
}
