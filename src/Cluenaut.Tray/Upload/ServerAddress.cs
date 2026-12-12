using System.Reflection;

namespace Cluenaut.Tray.Upload;

/// <summary>
/// Where captures are sent. It is set when the app is built, from the <c>ServerAddress</c> property of
/// the project, so that a development build can point elsewhere.
/// </summary>
internal static class ServerAddress
{
    public static Uri FromBuild() => Parse(
        typeof(ServerAddress).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(attribute => attribute.Key == "ServerAddress")
            ?.Value);

    /// <exception cref="InvalidOperationException">
    /// The address is not one the token can safely be sent to: HTTPS, or HTTP on this PC.
    /// </exception>
    public static Uri Parse(string? value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var address)
            && (address.Scheme == Uri.UriSchemeHttps
                || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)))
        {
            return address;
        }

        throw new InvalidOperationException($"The server address must use HTTPS, but is '{value}'.");
    }
}
