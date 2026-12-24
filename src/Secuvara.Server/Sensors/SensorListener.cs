using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;
using Secuvara.Server.Ipc;
using Secuvara.Server.Storage;

namespace Secuvara.Server.Sensors;

/// <summary>Lets sensors on other machines connect, if the startup file says so.</summary>
internal static class SensorListener
{
    public const string RequestLimit = "sensors";

    private const int MaxConnections = 1000;
    private const int MaxConnectionsPerAddress = 100;

    // A sensor asks a few times per second. Whoever asks more often has to wait.
    private const int RequestsPerSecond = 20;
    private const int RequestBurst = 100;
    private const int MaxWaitingRequests = 100;

    private static readonly TimeSpan s_handshakeTimeout = TimeSpan.FromSeconds(10);

    public static void AddSensorListener(
        this WebApplicationBuilder builder, SensorListenerOptions options, string dataDirectory)
    {
        builder.Services.AddSingleton<SensorDirectory>();
        builder.Services.AddSingleton<SensorInvitations>();
        builder.Services.AddSingleton<SensorAdministration>();
        builder.Services.AddSingleton<JoinCodes>();
        builder.Services.AddRateLimiter(limiter => limiter.AddPolicy(RequestLimit, LimitRequests));

        if (options.GetAddress() is not { } address)
        {
            return;
        }

        var keys = Path.Combine(dataDirectory, PrivateDirectory.Keys);
        PrivateDirectory.Prepare(keys);
        var identity = ServerIdentity.LoadOrCreate(keys);

        builder.Services.AddSingleton(identity);
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(address, options.Port, listen =>
        {
            var limit = new ConnectionLimit(MaxConnections, MaxConnectionsPerAddress);

            listen.Protocols = HttpProtocols.Http2;
            listen.Use(limit.Apply);
            Entrance.Sensors.Mark(listen);
            listen.UseHttps(https => ConfigureHttps(https, identity, kestrel.ApplicationServices));
        }));
    }

    private static void ConfigureHttps(
        HttpsConnectionAdapterOptions https, ServerIdentity identity, IServiceProvider services)
    {
        var directory = services.GetRequiredService<SensorDirectory>();
        var invitations = services.GetRequiredService<SensorInvitations>();

        https.ServerCertificate = identity.Certificate;
        https.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
        https.HandshakeTimeout = s_handshakeTimeout;
        https.ClientCertificateMode = ClientCertificateMode.RequireCertificate;

        // Strangers get no further than this, unless somebody expects a new sensor.
        https.ClientCertificateValidation = (certificate, _, _) =>
            directory.Find(PinnedCertificate.FingerprintOf(certificate)) is not null || invitations.AnyOpen;
    }

    private static RateLimitPartition<string> LimitRequests(HttpContext context) =>
        Entrance.Of(context) == Entrance.Sensors && context.Connection.ClientCertificate is { } certificate
            ? RateLimitPartition.GetTokenBucketLimiter(
                PinnedCertificate.FingerprintOf(certificate),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = RequestBurst,
                    TokensPerPeriod = RequestsPerSecond,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                    QueueLimit = MaxWaitingRequests,
                })
            : RateLimitPartition.GetNoLimiter(string.Empty);
}
