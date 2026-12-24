using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Secuvara.Contracts.Startup;

/// <summary>
/// Where the web panel listens. Only the startup file and the environment can change this, so that
/// nobody locks themselves out through the panel.
/// </summary>
public sealed record PanelOptions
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

    /// <exception cref="InvalidStartupFileException">The files cannot be used.</exception>
    public X509Certificate2 LoadCertificate()
    {
        try
        {
            using var certificate = X509Certificate2.CreateFromPemFile(CertificatePath!, CertificateKeyPath!);

            // Windows cannot use a key that only exists in memory.
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new InvalidStartupFileException($"The certificate cannot be used. {exception.Message}", exception);
        }
    }
}
