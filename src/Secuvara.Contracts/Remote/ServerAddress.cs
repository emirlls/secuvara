using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Secuvara.Contracts.Remote;

/// <summary>Where a server listens for the sensors of other machines.</summary>
public sealed record ServerAddress
{
    public const int DefaultPort = 8471;

    private ServerAddress(string host, int port) => (Host, Port) = (host, port);

    /// <summary>A name or an address, the latter without brackets.</summary>
    public string Host { get; }

    public int Port { get; }

    public Uri Uri => new UriBuilder(Uri.UriSchemeHttps, Host, Port).Uri;

    /// <summary>Accepts a name or an address, with or without a port.</summary>
    public static bool TryParse(string? text, [NotNullWhen(true)] out ServerAddress? address)
    {
        address = null;
        var candidate = text?.Trim() ?? string.Empty;

        // An IPv6 address without brackets looks as if it had a port.
        if (Uri.CheckHostName(candidate) == UriHostNameType.IPv6 && !candidate.StartsWith('['))
        {
            candidate = $"[{candidate}]";
        }

        // The scheme has no default port, so that a missing one is noticed.
        if (!Uri.TryCreate($"secuvara://{candidate}", UriKind.Absolute, out var uri)
            || uri.Host.Length == 0
            || uri.UserInfo.Length > 0
            || uri.PathAndQuery.Length > 1
            || uri.Fragment.Length > 0
            || candidate.EndsWith('/')
            || uri.Port == 0
            || Uri.CheckHostName(uri.IdnHost) == UriHostNameType.Unknown)
        {
            return false;
        }

        address = new ServerAddress(uri.IdnHost, uri.Port < 0 ? DefaultPort : uri.Port);
        return true;
    }

    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture, $"{(Host.Contains(':', StringComparison.Ordinal) ? $"[{Host}]" : Host)}:{Port}");
}
