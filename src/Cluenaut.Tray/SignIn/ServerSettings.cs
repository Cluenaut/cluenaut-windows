using System.Text.Json;
using System.Text.Json.Serialization;
using Cluenaut.Capture.Compression;
using Cluenaut.Tray.Upload;

namespace Cluenaut.Tray.SignIn;

/// <summary>What the server tells the app, at sign-in and from <c>GET /api/me</c>.</summary>
/// <param name="Email">Set by <c>GET /api/me</c> only.</param>
internal sealed record ServerSettings(
    UploadOptions UploadOptions,
    string? LatestVersion,
    string? Email = null,
    Quota? Quota = null);

/// <summary>
/// The upload options as the server writes them. Other properties, such as the WebP quality that earlier
/// versions of the server sent, are ignored: the quality is the app's own.
/// </summary>
internal sealed record WireUploadOptions(
    [property: JsonPropertyName("max_pixels")] int? MaxPixels,
    [property: JsonPropertyName("max_file_size")] int? MaxFileSize)
{
    /// <summary>The options, or null if one is missing or out of range: they go to the compressor.</summary>
    public UploadOptions? Validate() =>
        this is { MaxPixels: >= 1 and var pixels, MaxFileSize: >= 1 and var size }
            ? new UploadOptions(pixels, size)
            : null;
}

/// <summary>
/// Any answer of the server that this app reads: a token, an OAuth error, or the account. Every
/// property is optional, so that each caller checks what it needs.
/// </summary>
internal sealed record ServerAnswer(
    [property: JsonPropertyName("access_token")] string? AccessToken,
    [property: JsonPropertyName("token_type")] string? TokenType,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("email")] string? Email,
    [property: JsonPropertyName("latest_app_version")] string? LatestVersion,
    [property: JsonPropertyName("upload_options")] WireUploadOptions? UploadOptions,
    [property: JsonPropertyName("quota")] JsonElement? RawQuota = null)
{
    /// <summary>The answer, or null if the text is not a JSON object of the expected shape.</summary>
    public static ServerAnswer? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ServerAnswer>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The settings, or null if the upload options are missing or odd. An odd quota is left out.</summary>
    public ServerSettings? Settings() =>
        UploadOptions?.Validate() is { } options ? new ServerSettings(options, LatestVersion, Email, ReadQuota()) : null;

    private Quota? ReadQuota()
    {
        try
        {
            return RawQuota?.Deserialize<WireQuota>()?.Validate();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
