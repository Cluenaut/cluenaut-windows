namespace Cluenaut.Tray.SignIn;

/// <summary>The outcome of the last attempt to reach the server.</summary>
/// <param name="Reached">Whether the server answered as it should.</param>
/// <param name="At">When the attempt was made.</param>
/// <param name="UnreachableSince">When the attempts started to fail, if the last one did.</param>
/// <param name="Problem">Why the last attempt failed, in a few words, or null if it did not.</param>
internal sealed record ServerContact(
    bool Reached,
    DateTimeOffset At,
    DateTimeOffset? UnreachableSince,
    string? Problem = null);
