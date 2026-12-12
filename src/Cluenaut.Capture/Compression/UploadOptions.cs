namespace Cluenaut.Capture.Compression;

/// <summary>
/// The limits the server sets to protect itself. The initial values are the web app's, which it
/// documents under "Upload options" in its specification; the app uses them until the server answers.
/// The WebP quality is the app's own and is no option.
/// </summary>
public sealed record UploadOptions(
    int MaxPixels = 11_059_200,
    int MaxFileSize = 2_097_152);
