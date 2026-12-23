using System.Net;

namespace Secuvara.Server.Panel;

/// <summary>
/// Where the web panel listens. Only the startup file and the environment can change this, so that
/// nobody locks themselves out through the panel.
/// </summary>
internal sealed record PanelOptions
{
    public const int DefaultPort = 8470;

    public string Address { get; init; } = "127.0.0.1";

    public int Port { get; init; } = DefaultPort;

    /// <summary>A PEM file with the certificate, followed by its intermediate certificates.</summary>
    public string? CertificatePath { get; init; }

    /// <summary>A PEM file with the private key.</summary>
    public string? CertificateKeyPath { get; init; }

    /// <summary>
    /// The names by which browsers reach the panel, besides localhost. Requests for other names are
    /// refused, because a hostile website could point its own name at this machine.
    /// </summary>
    public IReadOnlyList<string> HostNames { get; init; } = [];

    /// <summary>The address to open in a browser.</summary>
    public string PublicAddress =>
        $"{(UsesHttps ? "https" : "http")}://{(HostNames.Count > 0 ? HostNames[0] : "localhost")}:{Port}";

    public bool UsesHttps => CertificatePath is not null;

    public IPAddress GetAddress()
    {
        if (!IPAddress.TryParse(Address, out var address))
        {
            throw new InvalidStartupFileException($"'{Address}' is not an IP address.");
        }

        if (Port is < 0 or > ushort.MaxValue)
        {
            throw new InvalidStartupFileException($"{Port} is not a valid port.");
        }

        if ((CertificatePath is null) != (CertificateKeyPath is null))
        {
            throw new InvalidStartupFileException("A certificate requires both its file and its key file.");
        }

        if (!IPAddress.IsLoopback(address) && !UsesHttps)
        {
            throw new InvalidStartupFileException(
                $"The panel can only listen on {address} with a certificate. Without one, passwords could be read"
                + " on the network. Configure a certificate, or keep 127.0.0.1 and use a reverse proxy with HTTPS.");
        }

        return address;
    }
}
