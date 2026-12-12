using System.Text.Json.Serialization;

namespace Cluenaut.Tray.Upload;

/// <summary>What an account has used of a limit, and the limit.</summary>
internal sealed record Usage(long Used, long Limit);

/// <summary>The device's uploads in the last hour, and when the oldest one that counts leaves the window.</summary>
internal sealed record UploadRate(int Limit, int Remaining, DateTimeOffset? ResetsAt);

/// <summary>Where the account and this device stand against their limits, as the server reports them.</summary>
internal sealed record Quota(Usage Images, Usage Bytes, UploadRate Uploads)
{
    /// <summary>Whether an image of this many bytes would fit, as far as the quota says.</summary>
    public bool Allows(long bytes) => Images.Used < Images.Limit && Bytes.Used + bytes <= Bytes.Limit;
}

/// <summary>A quota, with the time the server reported it.</summary>
internal sealed record QuotaReading(Quota Quota, DateTimeOffset At);

internal sealed record WireUsage(
    [property: JsonPropertyName("used")] long? Used,
    [property: JsonPropertyName("limit")] long? Limit);

internal sealed record WireUploadRate(
    [property: JsonPropertyName("limit")] int? Limit,
    [property: JsonPropertyName("remaining")] int? Remaining,
    [property: JsonPropertyName("resets_at")] DateTimeOffset? ResetsAt);

/// <summary>The quota as the server writes it, in <c>GET /api/me</c> and the answers to an upload.</summary>
internal sealed record WireQuota(
    [property: JsonPropertyName("images")] WireUsage? Images,
    [property: JsonPropertyName("bytes")] WireUsage? Bytes,
    [property: JsonPropertyName("uploads")] WireUploadRate? Uploads)
{
    /// <summary>The quota, or null if a part is missing or negative.</summary>
    public Quota? Validate() =>
        this is
        {
            Images: { Used: >= 0 and var imagesUsed, Limit: >= 0 and var imagesLimit },
            Bytes: { Used: >= 0 and var bytesUsed, Limit: >= 0 and var bytesLimit },
            Uploads: { Limit: >= 0 and var uploadLimit, Remaining: >= 0 and var remaining } uploads,
        }
            ? new Quota(
                new Usage(imagesUsed, imagesLimit),
                new Usage(bytesUsed, bytesLimit),
                new UploadRate(uploadLimit, remaining, uploads.ResetsAt))
            : null;
}
