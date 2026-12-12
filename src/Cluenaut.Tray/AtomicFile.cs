namespace Cluenaut.Tray;

/// <summary>
/// Writes a file so that a failure never leaves half of it: the content goes to a temporary file beside it,
/// which is then moved over it.
/// </summary>
internal static class AtomicFile
{
    /// <summary>The ending of the temporary file; the captures folder counts and clears such files.</summary>
    public const string TemporaryExtension = ".tmp";

    public static void WriteAllBytes(string path, byte[] content)
    {
        var temporary = path + TemporaryExtension;

        File.WriteAllBytes(temporary, content);
        File.Move(temporary, path, overwrite: true);
    }

    public static void WriteAllText(string path, string content) =>
        WriteAllBytes(path, new System.Text.UTF8Encoding(false).GetBytes(content));

    public static void Copy(string from, string to)
    {
        var temporary = to + TemporaryExtension;

        File.Copy(from, temporary, overwrite: true);
        File.Move(temporary, to, overwrite: true);
    }
}
