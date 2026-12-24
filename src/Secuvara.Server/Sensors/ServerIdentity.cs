using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;
using Secuvara.Server.Panel;

namespace Secuvara.Server.Sensors;

/// <summary>
/// The certificate by which sensors recognize this server. If it is lost, all of them have to join
/// again.
/// </summary>
internal sealed class ServerIdentity
{
    private const string FileName = "sensors.pem";

    private ServerIdentity(X509Certificate2 certificate) => Certificate = certificate;

    public X509Certificate2 Certificate { get; }

    public string Fingerprint => PinnedCertificate.FingerprintOf(Certificate);

    /// <param name="directory">A directory that only the server can open.</param>
    public static ServerIdentity LoadOrCreate(string directory)
    {
        var path = Path.Combine(directory, FileName);

        try
        {
            if (!File.Exists(path))
            {
                // A crash must not leave half a file behind.
                var incomplete = $"{path}.tmp";
                File.WriteAllText(incomplete, PinnedCertificate.CreatePem("Secuvara server"));
                File.Move(incomplete, path);
            }

            return new ServerIdentity(PinnedCertificate.Load(File.ReadAllText(path)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or CryptographicException or ArgumentException)
        {
            throw new InvalidStartupFileException($"'{path}' cannot be used. {exception.Message}", exception);
        }
    }
}
