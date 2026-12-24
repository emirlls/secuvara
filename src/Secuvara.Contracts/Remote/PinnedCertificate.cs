using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Secuvara.Contracts.Remote;

/// <summary>
/// Certificates that nobody else has to sign. Server and sensor know the fingerprint of each other,
/// so neither an authority nor a correct clock is needed.
/// </summary>
public static class PinnedCertificate
{
    public const int FingerprintBytes = SHA256.HashSizeInBytes;

    /// <summary>Returns a new certificate and its key as PEM.</summary>
    public static string CreatePem(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var certificate = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256)
            .CreateSelfSigned(DateTimeOffset.UnixEpoch, new DateTimeOffset(9999, 12, 31, 0, 0, 0, TimeSpan.Zero));

        return $"{certificate.ExportCertificatePem()}\n{key.ExportPkcs8PrivateKeyPem()}\n";
    }

    /// <exception cref="CryptographicException">The text is not what <see cref="CreatePem"/> returned.</exception>
    public static X509Certificate2 Load(string pem)
    {
        using var certificate = X509Certificate2.CreateFromPem(pem, pem);

        // Windows cannot use a key that only exists in memory.
        return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pkcs12), password: null);
    }

    public static string FingerprintOf(X509Certificate certificate) =>
        Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));
}
