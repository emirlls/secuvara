using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Net.Client;
using Secuvara.Application.Access;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;
using Secuvara.Server.Sensors;

namespace Secuvara.IntegrationTests;

/// <summary>Plays the sensor of another machine.</summary>
internal sealed class RemoteMachine : IDisposable
{
    private readonly GrpcChannel _channel;
    private int _reference;

    private RemoteMachine(ServerConnection connection)
    {
        Connection = connection;
        _channel = RemoteChannel.Create(connection);
    }

    public ServerConnection Connection { get; }

    public GrpcChannel Channel => _channel;

    public SensorGateway.SensorGatewayClient Gateway => new(_channel);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static SensorListenerOptions Listener { get; } = new() { Address = "127.0.0.1", Port = 0 };

    public static JoinCode Invite(RunningServer server, string name)
    {
        var result = server.GetService<JoinCodes>().Create(new Actor("admin"), name);
        Assert.Equal(Server.Sensors.JoinCodeError.None, result.Error);
        Assert.True(JoinCode.TryParse(result.Code!, out var code));
        return code;
    }

    /// <summary>A machine with a certificate that the server does not know.</summary>
    public static RemoteMachine CreateStranger(RunningServer server, string? expectedFingerprint = null)
    {
        Assert.True(ServerAddress.TryParse(server.SensorAddress!.Authority, out var address));
        return new RemoteMachine(new ServerConnection(
            address,
            expectedFingerprint ?? server.GetService<ServerIdentity>().Fingerprint,
            PinnedCertificate.CreatePem("test")));
    }

    public static async Task<RemoteMachine> JoinAsync(RunningServer server, string name)
    {
        var machine = CreateStranger(server);
        Assert.Equal(name, await machine.JoinAsync(Invite(server, name)));
        return machine;
    }

    public async Task<string> JoinAsync(JoinCode code) =>
        (await new SensorEnrollment.SensorEnrollmentClient(_channel).JoinAsync(
            new JoinRequest { Secret = ByteString.CopyFrom(code.Secret) }, cancellationToken: Token)).Name;

    /// <summary>Reports failed logins, ten of which are enough for an incident.</summary>
    public async Task ReportFailuresAsync(int count, string host = "whatever", DateTime? at = null)
    {
        var time = at ?? DateTime.UtcNow.AddMinutes(-1);
        var request = new SendEventsRequest { Source = "journal/sshd", Host = host, Position = $"p{_reference}" };
        request.Events.AddRange(Enumerable.Range(0, count).Select(i => new Event
        {
            Type = "auth.failure",
            OccurredAt = time.AddMilliseconds(i).ToTimestamp(),
            SourceRef = $"{++_reference}",
            SourceIp = "203.0.113.7",
            User = "root",
        }));
        await Gateway.SendEventsAsync(request, cancellationToken: Token);
    }

    public void Dispose() => _channel.Dispose();
}
