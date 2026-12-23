using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Secuvara.Application.Settings;

/// <summary>A certificate as it is kept in the settings: Base64, without line breaks or a private key.</summary>
internal static class TrustedCertificate
{
    private const int MaxLength = 20_000;

    /// <summary>Accepts a PEM file or the stored form. Returns null when there is no certificate in it.</summary>
    public static string? Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        if (text.Length > MaxLength)
        {
            return null;
        }

        try
        {
            using var certificate = text.Contains("-----BEGIN", StringComparison.Ordinal)
                ? X509Certificate2.CreateFromPem(text)
                : X509CertificateLoader.LoadCertificate(Convert.FromBase64String(text));

            return Convert.ToBase64String(certificate.RawData);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }

    public static string Describe(string stored) =>
        stored.Length == 0 ? string.Empty : $"SHA-256 {Convert.ToHexString(SHA256.HashData(Convert.FromBase64String(stored)))}";
}
