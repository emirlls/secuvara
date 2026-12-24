using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using Grpc.Net.Client;

namespace Secuvara.Contracts.Remote;

/// <summary>Creates gRPC channels to a server on another machine. Both sides prove who they are.</summary>
public static class RemoteChannel
{
    // The replies to a sensor are tiny.
    private const int MaxReceivedBytes = 64 * 1024;

    private static readonly TimeSpan s_connectTimeout = TimeSpan.FromSeconds(10);

    // Notices a connection that a firewall or a restart cut silently.
    private static readonly TimeSpan s_pingDelay = TimeSpan.FromSeconds(30);

    public static GrpcChannel Create(ServerConnection connection)
    {
        var identity = PinnedCertificate.Load(connection.Identity);
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = s_connectTimeout,
            KeepAlivePingDelay = s_pingDelay,
            SslOptions = new SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,

                // Always the same one, no matter which authorities the other side names.
                LocalCertificateSelectionCallback = (_, _, _, _, _) => identity,

                // The fingerprint decides, so the name, the issuer and the dates do not matter.
                RemoteCertificateValidationCallback = (_, certificate, _, _) => IsExpected(certificate, connection),
            },
        };

        return GrpcChannel.ForAddress(connection.Server.Uri, new GrpcChannelOptions
        {
            HttpHandler = handler,
            DisposeHttpClient = true,
            MaxReceiveMessageSize = MaxReceivedBytes,
        });
    }

    private static bool IsExpected(X509Certificate? certificate, ServerConnection connection) =>
        certificate is not null && PinnedCertificate.FingerprintOf(certificate) == connection.ServerFingerprint;
}
