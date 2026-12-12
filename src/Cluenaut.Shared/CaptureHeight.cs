namespace Cluenaut.Shared;

/// <summary>The maximum heights the user can choose for a capture. No height means Original: no resizing.</summary>
public static class CaptureHeight
{
    public static IReadOnlyList<int> Choices { get; } = [2160, 1440, 1080, 720];

    /// <summary>Whether a value is one the user can choose: Original (null) or one of the heights.</summary>
    public static bool IsChoice(int? height) => height is null || Choices.Contains(height.Value);
}
