namespace Cluenaut.Capture;

/// <summary>A screenshot could not be taken.</summary>
public sealed class CaptureException(string message, Exception? innerException = null)
    : Exception(message, innerException);
