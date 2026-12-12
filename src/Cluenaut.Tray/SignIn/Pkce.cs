using System.Security.Cryptography;
using System.Text;

namespace Cluenaut.Tray.SignIn;

/// <summary>The random values of one sign-in: the PKCE verifier and challenge (S256), and <c>state</c>.</summary>
internal sealed class Pkce
{
    private Pkce(string verifier, string state)
    {
        Verifier = verifier;
        State = state;
        Challenge = ChallengeFor(verifier);
    }

    /// <summary>A secret: sent only to the token endpoint, never logged.</summary>
    public string Verifier { get; }

    public string Challenge { get; }

    public string State { get; }

    public static Pkce Create() => new(RandomValue(), RandomValue());

    /// <summary>The S256 challenge: the unpadded base64url of the SHA-256 of the verifier.</summary>
    public static string ChallengeFor(string verifier) =>
        Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    /// <summary>256 bits, as 43 characters of base64url: within the 43 to 128 that RFC 7636 allows.</summary>
    private static string RandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
