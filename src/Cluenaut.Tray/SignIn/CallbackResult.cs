using System.Collections.Specialized;
using System.Security.Cryptography;
using System.Text;

namespace Cluenaut.Tray.SignIn;

internal enum CallbackKind
{
    /// <summary>The browser brought a code.</summary>
    Code,

    /// <summary>The user refused on the approval page.</summary>
    Denied,

    /// <summary>Not an answer to this sign-in: a wrong or missing state, or neither a code nor a refusal.</summary>
    Invalid,
}

/// <param name="Code">A secret, set only for <see cref="CallbackKind.Code"/>; never logged.</param>
internal sealed record CallbackResult(CallbackKind Kind, string? Code = null)
{
    /// <summary>
    /// Reads the query of the request to the loopback address. The <c>state</c> must be the one this
    /// sign-in sent, whatever else the request says: another page or program on the PC could call the
    /// listener.
    /// </summary>
    public static CallbackResult Read(NameValueCollection query, string expectedState)
    {
        var state = query["state"];

        if (state is null || !SameText(state, expectedState))
        {
            return new CallbackResult(CallbackKind.Invalid);
        }

        if (query["error"] is { } error)
        {
            return error == "access_denied"
                ? new CallbackResult(CallbackKind.Denied)
                : new CallbackResult(CallbackKind.Invalid);
        }

        return query["code"] is { Length: > 0 } code
            ? new CallbackResult(CallbackKind.Code, code)
            : new CallbackResult(CallbackKind.Invalid);
    }

    private static bool SameText(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
