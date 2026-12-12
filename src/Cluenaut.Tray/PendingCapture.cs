using Cluenaut.Capture.Compression;
using Cluenaut.Capture.Programs;

namespace Cluenaut.Tray;

/// <summary>A capture ready to upload. It lives in memory only, and is never written to disk.</summary>
internal sealed record PendingCapture(
    Guid Id,
    DateTimeOffset CapturedAt,
    ProgramDetails Program,
    CompressedImage Image);
