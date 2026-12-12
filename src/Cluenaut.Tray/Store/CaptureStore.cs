using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cluenaut.Capture.Programs;

namespace Cluenaut.Tray.Store;

/// <summary>A capture kept in the captures folder: its details, and where its image is.</summary>
/// <param name="Account">
/// The email of the account it was taken under, which is the only one that uploads it; or <see cref="NoAccount"/>
/// when none was known, and the next account that connects uploads it.
/// </param>
internal sealed record StoredCapture(
    Guid Id,
    string Account,
    DateTimeOffset CapturedAt,
    ProgramDetails Program,
    string ImagePath,
    long Size,
    string? FailedReason = null)
{
    /// <summary>The account of a capture taken while no account was known.</summary>
    public const string NoAccount = "";

    public bool HasAccount => Account.Length > 0;
}

/// <summary>What the upload queue needs of the captures folder, so that tests can stand in for it.</summary>
internal interface ICaptureKeeper
{
    /// <summary>Removes a capture: only once the server confirms it, or the user asks.</summary>
    void Delete(StoredCapture capture);

    /// <summary>Records that the server refused the capture for good, so that it is not tried again after a restart.</summary>
    StoredCapture MarkFailed(StoredCapture capture, string reason);

    /// <summary>Takes a failed capture back into the queue.</summary>
    StoredCapture ClearFailed(StoredCapture capture);
}

/// <summary>A file in the captures folder that is not a usable capture. It is reported and left alone.</summary>
internal sealed record StoreProblem(string Path, string Reason);

internal sealed record StoreListing(IReadOnlyList<StoredCapture> Captures, IReadOnlyList<StoreProblem> Problems);

internal sealed record StoreUsage(int Count, long Bytes);

internal enum StoreFailure
{
    /// <summary>The folder cannot be reached or written to, for example a drive that is unplugged.</summary>
    Unavailable,

    /// <summary>The folder holds as many captures or bytes as its limits allow.</summary>
    Full,
}

internal sealed class CaptureStoreException(StoreFailure failure, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public StoreFailure Failure { get; } = failure;
}

/// <summary>
/// The captures folder: for each capture a WebP file and a JSON file with its details, named after its id.
/// A capture is deleted only by <see cref="Delete"/>, which the caller calls when the server confirms it or
/// the user asks. Nothing here ever writes anywhere but the folder it was given.
/// </summary>
/// <param name="folder">An absolute path. It is never replaced by another folder.</param>
internal sealed class CaptureStore(
    string folder,
    int maxCaptures = CaptureStore.DefaultMaxCaptures,
    long maxBytes = CaptureStore.DefaultMaxBytes,
    TimeProvider? time = null)
    : ICaptureKeeper
{
    public const int DefaultMaxCaptures = Cluenaut.Shared.CaptureLimits.MaxCaptures;
    public const long DefaultMaxBytes = Cluenaut.Shared.CaptureLimits.MaxMegabytes * Cluenaut.Shared.CaptureLimits.BytesPerMegabyte;

    private const string ImageExtension = ".webp";
    private const string DetailsExtension = ".json";
    private const string TemporaryExtension = AtomicFile.TemporaryExtension;

    private readonly Lock _lock = new();

    private string _folder = folder;
    private int _maxCaptures = maxCaptures;
    private long _maxBytes = maxBytes;

    // What the folder holds, kept up to date by Save, Delete and Rewrite, so that a capture or a status does
    // not list the folder. Someone else may change the folder, so it is read again once it is old.
    private static readonly TimeSpan UsageLifetime = TimeSpan.FromSeconds(30);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private StoreUsage? _usage;
    private long _usageRead;

    public string Folder
    {
        get
        {
            lock (_lock)
            {
                return _folder;
            }
        }
    }

    /// <summary>
    /// Writes the compressed image and the details. Each file is written under a temporary name and renamed
    /// when complete; the details go last, so a capture exists only once both are there.
    /// </summary>
    /// <exception cref="CaptureStoreException">The folder is unavailable or full; nothing is written.</exception>
    /// <param name="account">The connected account's email, or <see cref="StoredCapture.NoAccount"/> if none is known.</param>
    public StoredCapture Save(string account, PendingCapture capture)
    {
        lock (_lock)
        {
            EnsureAvailable();

            var usage = CurrentUsage();

            if (usage.Count >= _maxCaptures || usage.Bytes + capture.Image.Data.Length > _maxBytes)
            {
                throw new CaptureStoreException(StoreFailure.Full, "The captures folder is full.");
            }

            var image = PathOf(capture.Id, ImageExtension);
            var details = PathOf(capture.Id, DetailsExtension);

            try
            {
                AtomicFile.WriteAllBytes(image, capture.Image.Data);
                AtomicFile.WriteAllBytes(details, JsonSerializer.SerializeToUtf8Bytes(new WireDetails(
                    capture.Id,
                    account,
                    capture.CapturedAt,
                    capture.Program.ExecutableTitle,
                    capture.Program.Executable,
                    SteamTitle: capture.Program.SteamTitle)));

                Adjust(1, capture.Image.Data.Length + SizeOf(details));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Don't leave half of a capture behind. The folder is not replaced by another.
                TryDelete(image);
                TryDelete(details);
                _usage = null;

                throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder cannot be written to.", e);
            }

            return new StoredCapture(
                capture.Id,
                account,
                capture.CapturedAt,
                capture.Program,
                image,
                capture.Image.Data.Length);
        }
    }

    /// <summary>
    /// Every capture in the folder, oldest first, and the files that are not captures. A folder that
    /// someone copied or moved here is read the same way. The captures that <paramref name="skip"/> names are
    /// left out.
    /// </summary>
    /// <param name="skip">Says which captures to leave out, by id, without reading them.</param>
    /// <exception cref="CaptureStoreException">The folder is unavailable.</exception>
    public StoreListing List(Func<Guid, bool>? skip = null)
    {
        lock (_lock)
        {
            var captures = new List<StoredCapture>();
            var problems = new List<StoreProblem>();
            var files = ReadFiles();

            foreach (var details in files.Where(f => IsKind(f, DetailsExtension) && !IsSkipped(f, skip)))
            {
                if (Read(details) is { } capture)
                {
                    captures.Add(capture);
                }
                else
                {
                    problems.Add(new StoreProblem(details, "its details are not valid, or its image is missing"));
                }
            }

            foreach (var image in files.Where(f => IsKind(f, ImageExtension) && !IsSkipped(f, skip)))
            {
                if (!File.Exists(System.IO.Path.ChangeExtension(image, DetailsExtension)))
                {
                    problems.Add(new StoreProblem(image, "it has no details"));
                }
            }

            return new StoreListing(
                [.. captures.OrderBy(c => c.CapturedAt).ThenBy(c => c.Id)],
                problems);
        }
    }

    /// <summary>How many captures the folder holds and how many bytes they take, against its limits.</summary>
    /// <exception cref="CaptureStoreException">The folder is unavailable.</exception>
    public StoreUsage Usage()
    {
        lock (_lock)
        {
            EnsureAvailable();

            return CurrentUsage();
        }
    }

    public byte[] ReadImage(StoredCapture capture) => File.ReadAllBytes(capture.ImagePath);

    /// <summary>Uses another folder from now on. It moves nothing: see <see cref="MoveTo"/>.</summary>
    public void SetFolder(string folder)
    {
        lock (_lock)
        {
            _folder = folder;
            _usage = null;
        }
    }

    public int MaxCaptures
    {
        get
        {
            lock (_lock)
            {
                return _maxCaptures;
            }
        }
    }

    public long MaxBytes
    {
        get
        {
            lock (_lock)
            {
                return _maxBytes;
            }
        }
    }

    /// <summary>Changes the limits, keeping the folder.</summary>
    public void SetLimits(int maxCaptures, long maxBytes)
    {
        lock (_lock)
        {
            _maxCaptures = maxCaptures;
            _maxBytes = maxBytes;
        }
    }

    /// <summary>
    /// Whether a folder can be the captures folder: an absolute path that the app can write to. It makes the
    /// folder if its parent exists.
    /// </summary>
    /// <returns>Why not, in a sentence for the user, or null if it can.</returns>
    public static string? Check(string folder)
    {
        if (folder.Length == 0 || !IsAbsolute(folder))
        {
            return "The captures folder must be an absolute path, such as D:\\Captures.";
        }

        try
        {
            if (!Directory.Exists(folder))
            {
                var parent = System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(folder));

                if (parent is null || !Directory.Exists(parent))
                {
                    return "The captures folder cannot be found: its parent folder does not exist or the drive is not there.";
                }

                Directory.CreateDirectory(folder);
            }

            // Writing is the only proof that the app can.
            var probe = System.IO.Path.Combine(folder, ".write-test-" + Guid.NewGuid() + TemporaryExtension);
            File.WriteAllBytes(probe, []);
            File.Delete(probe);

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"The app cannot write to that folder: {e.Message}";
        }
    }

    /// <summary>
    /// Copies every capture of the current folder to another one, and then deletes the originals. Nothing is
    /// deleted unless every capture was copied. Call <see cref="SetFolder"/> afterwards. Files that are not
    /// captures stay where they are.
    /// </summary>
    /// <returns>How many captures moved.</returns>
    /// <exception cref="CaptureStoreException">
    /// The current folder is unavailable, or the other one cannot take the captures or is too full. Nothing changed.
    /// </exception>
    public int MoveTo(string folder)
    {
        lock (_lock)
        {
            if (Check(folder) is { } problem)
            {
                throw new CaptureStoreException(StoreFailure.Unavailable, problem);
            }

            var captures = List().Captures;
            var incoming = captures.Sum(c => c.Size + new FileInfo(DetailsPathOf(c)).Length);
            var existing = UsageOf(folder);

            if (existing.Count + captures.Count > _maxCaptures || existing.Bytes + incoming > _maxBytes)
            {
                throw new CaptureStoreException(StoreFailure.Full, "The new folder cannot hold the captures within the limits.");
            }

            var copies = new List<string>();

            try
            {
                foreach (var capture in captures)
                {
                    var image = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(capture.ImagePath));
                    var details = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(DetailsPathOf(capture)));

                    // The same order as when a capture is saved: the details last.
                    AtomicFile.Copy(capture.ImagePath, image);
                    copies.Add(image);
                    AtomicFile.Copy(DetailsPathOf(capture), details);
                    copies.Add(details);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                foreach (var copy in copies)
                {
                    TryDelete(copy);
                }

                throw new CaptureStoreException(StoreFailure.Unavailable, "The captures could not be copied to the new folder.", e);
            }

            foreach (var capture in captures)
            {
                try
                {
                    Delete(capture);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // The copy is complete: a leftover original is listed again if the old folder is used.
                    Console.Error.WriteLine($"An original could not be deleted after the move: {e.Message}");
                }
            }

            _usage = null;

            return captures.Count;
        }
    }

    private static bool IsAbsolute(string folder) => System.IO.Path.IsPathFullyQualified(folder);

    private static string DetailsPathOf(StoredCapture capture) => System.IO.Path.ChangeExtension(capture.ImagePath, DetailsExtension);

    /// <summary>
    /// Removes a capture. Call it only when the server confirms the capture or the user asks. The details
    /// go first, so that an interrupted deletion leaves an image that is reported, not details with no image.
    /// </summary>
    public void Delete(StoredCapture capture)
    {
        lock (_lock)
        {
            var freed = SizeOf(DetailsPathOf(capture)) + SizeOf(capture.ImagePath);

            File.Delete(DetailsPathOf(capture));
            File.Delete(capture.ImagePath);
            Adjust(-1, -freed);
        }
    }

    private string PathOf(Guid id, string extension) => System.IO.Path.Combine(_folder, id.ToString() + extension);

    // The name of a capture's files is its id: one that the caller knows is not read or reported again.
    private static bool IsSkipped(string file, Func<Guid, bool>? skip) =>
        skip is not null
        && Guid.TryParse(System.IO.Path.GetFileNameWithoutExtension(file), out var id)
        && skip(id);

    private static bool IsKind(string file, string extension) =>
        string.Equals(System.IO.Path.GetExtension(file), extension, StringComparison.OrdinalIgnoreCase);

    // The folder is made only when its parent exists, so that a drive that is gone is not recreated as
    // a folder on another one, and the first capture can make the default folder.
    private void EnsureAvailable()
    {
        try
        {
            if (!IsAbsolute(_folder))
            {
                throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder is not an absolute path.");
            }

            if (!Directory.Exists(_folder))
            {
                var parent = System.IO.Path.GetDirectoryName(System.IO.Path.TrimEndingDirectorySeparator(_folder));

                if (parent is null || !Directory.Exists(parent))
                {
                    throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder cannot be found.");
                }

                Directory.CreateDirectory(_folder);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder cannot be reached.", e);
        }
    }

    private string[] ReadFiles()
    {
        // Listing never makes the folder: a missing one is unavailable, not empty.
        try
        {
            if (!IsAbsolute(_folder) || !Directory.Exists(_folder))
            {
                throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder cannot be found.");
            }

            return Directory.GetFiles(_folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder cannot be read.", e);
        }
    }

    private StoreUsage CurrentUsage()
    {
        if (_usage is { } known && _time.GetElapsedTime(_usageRead) < UsageLifetime)
        {
            return known;
        }

        var fresh = UsageOf(_folder);

        _usage = fresh;
        _usageRead = _time.GetTimestamp();

        return fresh;
    }

    // A change that this store made, so that the next answer needs no listing. A change to an unknown
    // usage waits for the next listing.
    private void Adjust(int count, long bytes)
    {
        if (_usage is { } known)
        {
            _usage = new StoreUsage(Math.Max(0, known.Count + count), Math.Max(0, known.Bytes + bytes));
        }
    }

    private static long SizeOf(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    // The number of images and the size of all the files that belong to captures, temporary files included.
    private static StoreUsage UsageOf(string folder)
    {
        try
        {
            var files = Directory.GetFiles(folder).Where(f =>
                IsKind(f, ImageExtension) || IsKind(f, DetailsExtension) || IsKind(f, TemporaryExtension)).ToArray();

            return new StoreUsage(
                files.Count(f => IsKind(f, ImageExtension)),
                files.Sum(f => new FileInfo(f).Length));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new CaptureStoreException(StoreFailure.Unavailable, "The captures folder cannot be read.", e);
        }
    }

    private static StoredCapture? Read(string detailsPath)
    {
        try
        {
            var wire = JsonSerializer.Deserialize<WireDetails>(File.ReadAllBytes(detailsPath));
            var image = System.IO.Path.ChangeExtension(detailsPath, ImageExtension);

            // The name says which capture the files are, so that a renamed file is not trusted.
            if (wire is not { Id: { } id, Account: { } account, CapturedAt: { } capturedAt, ExecutableTitle: { Length: > 0 } title }
                || id == Guid.Empty
                || System.IO.Path.GetFileNameWithoutExtension(detailsPath) != id.ToString()
                || !File.Exists(image))
            {
                return null;
            }

            return new StoredCapture(
                id,
                account,
                capturedAt,
                new ProgramDetails(title, wire.ExecutableFileName, wire.SteamTitle),
                image,
                new FileInfo(image).Length,
                wire.Failed is { Length: > 0 } failed ? failed : null);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public StoredCapture MarkFailed(StoredCapture capture, string reason) => Rewrite(capture, reason.Length > 0 ? reason : "failed");

    public StoredCapture ClearFailed(StoredCapture capture) => Rewrite(capture, null);

    // The details are written again under a temporary name and renamed, as when the capture was saved.
    private StoredCapture Rewrite(StoredCapture capture, string? failed)
    {
        lock (_lock)
        {
            var before = SizeOf(DetailsPathOf(capture));

            AtomicFile.WriteAllBytes(
                DetailsPathOf(capture),
                JsonSerializer.SerializeToUtf8Bytes(new WireDetails(
                    capture.Id,
                    capture.Account,
                    capture.CapturedAt,
                    capture.Program.ExecutableTitle,
                    capture.Program.Executable,
                    failed,
                    capture.Program.SteamTitle)));

            Adjust(0, SizeOf(DetailsPathOf(capture)) - before);

            return capture with { FailedReason = failed };
        }
    }
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(path + TemporaryExtension);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done: the next listing reports what is left.
        }
    }

    private sealed record WireDetails(
        [property: JsonPropertyName("capture_id")] Guid? Id,
        [property: JsonPropertyName("account")] string? Account,
        [property: JsonPropertyName("captured_at")] DateTimeOffset? CapturedAt,
        [property: JsonPropertyName("executable_title")] string? ExecutableTitle,
        [property: JsonPropertyName("executable_file_name")] string? ExecutableFileName,
        [property: JsonPropertyName("failed"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Failed = null,
        [property: JsonPropertyName("steam_title"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SteamTitle = null);
}
