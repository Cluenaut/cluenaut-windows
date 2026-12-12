using System.Text;

namespace Cluenaut.Capture.Programs;

/// <summary>
/// Finds the title that a game has in the Steam library. A game that Steam installed lives in
/// <c>&lt;library&gt;\steamapps\common\&lt;installdir&gt;</c>, and <c>&lt;library&gt;\steamapps\appmanifest_*.acf</c> says which
/// <c>installdir</c> belongs to which <c>name</c>. The library comes from the executable's own path, so no
/// registry entry or library list is read, and every library on every drive works.
/// </summary>
public static class SteamLibrary
{
    private const string CommonFolder = @"\steamapps\common\";
    private const string ManifestPattern = "appmanifest_*.acf";

    /// <summary>Reads the manifests of the library that holds a program, from the disk.</summary>
    public static string? FindOnDisk(string executablePath) =>
        Cache.GetOrAdd(executablePath, path => Find(path, ManifestsOnDisk, ReadText));

    // A game keeps its title while the app runs, and a capture should not read the manifests of a whole
    // library each time.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string?> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The Steam title of a program, or null if it is not in a Steam library.</summary>
    /// <param name="executablePath">The full path of the program's executable.</param>
    /// <param name="manifests">The manifest files of a <c>steamapps</c> folder.</param>
    /// <param name="readText">Reads a file, or returns null if it cannot be read.</param>
    public static string? Find(
        string executablePath,
        Func<string, IEnumerable<string>> manifests,
        Func<string, string?> readText)
    {
        var path = executablePath.Replace('/', '\\');
        var common = path.IndexOf(CommonFolder, StringComparison.OrdinalIgnoreCase);

        if (common < 0)
        {
            return null;
        }

        var rest = path[(common + CommonFolder.Length)..];
        var end = rest.IndexOf('\\');

        // The executable must be inside a game's folder, not be that folder.
        if (end <= 0)
        {
            return null;
        }

        var installDirectory = rest[..end];
        var steamApps = path[..(common + @"\steamapps".Length)];

        foreach (var manifest in manifests(steamApps))
        {
            if (readText(manifest) is not { } text || Vdf.Parse(text) is not { } root)
            {
                continue;
            }

            if (root.Child("AppState") is { } state
                && state.Text("installdir") is { } installdir
                && string.Equals(installdir, installDirectory, StringComparison.OrdinalIgnoreCase)
                && state.Text("name") is { Length: > 0 } name)
            {
                return name;
            }
        }

        return null;
    }

    private static IEnumerable<string> ManifestsOnDisk(string steamApps)
    {
        try
        {
            return Directory.EnumerateFiles(steamApps, ManifestPattern).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

/// <summary>A block of Valve's text format, such as an app manifest: quoted keys with a quoted value or a block.</summary>
internal sealed class Vdf
{
    private readonly List<(string Key, object Value)> _entries = [];

    /// <summary>The top level of a document, or null if the text is not well formed.</summary>
    public static Vdf? Parse(string text)
    {
        var tokens = Tokenize(text);
        var position = 0;
        var root = ReadEntries(tokens, ref position, nested: false);

        return root is not null && position == tokens.Count ? root : null;
    }

    /// <summary>The first block with a key, ignoring case.</summary>
    public Vdf? Child(string key) => Find(key) as Vdf;

    /// <summary>The first text value with a key, ignoring case.</summary>
    public string? Text(string key) => Find(key) as string;

    private object? Find(string key) =>
        _entries.FirstOrDefault(e => string.Equals(e.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

    // A block ends at its closing brace, and the document at the end of the text.
    private static Vdf? ReadEntries(List<string> tokens, ref int position, bool nested)
    {
        var block = new Vdf();

        while (position < tokens.Count)
        {
            var key = tokens[position];

            if (key == "}")
            {
                if (!nested)
                {
                    return null;
                }

                position++;

                return block;
            }

            // Braces are tokens of their own; quoted ones arrive marked.
            if (key == "{" || position + 1 >= tokens.Count)
            {
                return null;
            }

            var next = tokens[position + 1];

            if (next == "{")
            {
                position += 2;

                if (ReadEntries(tokens, ref position, nested: true) is not { } child)
                {
                    return null;
                }

                block._entries.Add((Unquote(key), child));
            }
            else if (next == "}")
            {
                return null;
            }
            else
            {
                block._entries.Add((Unquote(key), Unquote(next)));
                position += 2;
            }
        }

        return nested ? null : block;
    }

    // Quoted strings are stored with their quotes, so that a quoted brace is not mistaken for a block.
    private static string Unquote(string token) =>
        token.Length >= 2 && token[0] == '"' ? token[1..^1] : token;

    private static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var i = 0;

        while (i < text.Length)
        {
            var c = text[i];

            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (c is '{' or '}')
            {
                tokens.Add(c.ToString());
                i++;
            }
            else if (c == '"')
            {
                var value = new StringBuilder("\"");
                i++;

                while (i < text.Length && text[i] != '"')
                {
                    if (text[i] == '\\' && i + 1 < text.Length)
                    {
                        i++;
                        value.Append(text[i] switch { 'n' => '\n', 't' => '\t', var other => other });
                    }
                    else
                    {
                        value.Append(text[i]);
                    }

                    i++;
                }

                value.Append('"');
                tokens.Add(value.ToString());
                i++;
            }
            else
            {
                // An unquoted word, which Steam files do not use for what is read here.
                var start = i;

                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('{' or '}' or '"'))
                {
                    i++;
                }

                tokens.Add(text[start..i]);
            }
        }

        return tokens;
    }
}
