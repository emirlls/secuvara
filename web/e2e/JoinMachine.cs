#:project ../../src/Secuvara.Contracts/Secuvara.Contracts.csproj

// Plays the sensor of another machine for the browser tests: joins with a code, then reports the
// attack that also hit the first machine, and its network. Usage: JoinMachine.cs <server> <code>

using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;

if (!ServerAddress.TryParse(args[0], out var address) || !JoinCode.TryParse(args[1], out var code))
{
    return 1;
}

using var channel = RemoteChannel.Create(
    new ServerConnection(address, code.ServerFingerprint, PinnedCertificate.CreatePem("e2e")));
await new SensorEnrollment.SensorEnrollmentClient(channel).JoinAsync(
    new JoinRequest { Secret = ByteString.CopyFrom(code.Secret) });

var sensor = new SensorGateway.SensorGatewayClient(channel);
var now = DateTime.UtcNow;

// Its clock is two minutes late.
await sensor.SendHeartbeatAsync(new HeartbeatRequest
{
    SensorVersion = "1.2.3",
    SentAt = now.AddMinutes(-2).ToTimestamp(),
    Sources = { new SourceStatus { Name = "journal/sshd", State = SourceState.Working } },
});

var request = new SendEventsRequest { Source = "journal/sshd", Position = "1" };
request.Events.AddRange(Enumerable.Range(0, 12).Select(i => new Event
{
    Type = "auth.failure",
    OccurredAt = now.AddSeconds(i - 30).ToTimestamp(),
    SourceRef = $"{i}",
    SourceIp = "203.0.113.7",
    User = "root",
}));
await sensor.SendEventsAsync(request);

await sensor.ReportNetworkAsync(new ReportNetworkRequest
{
    Neighbors =
    {
        new Neighbor { Interface = "eth0", Address = "10.1.0.1", Mac = "00:00:5e:00:01:09", IsGateway = true },
        new Neighbor { Interface = "eth0", Address = "10.1.0.20", Mac = "02:00:00:00:00:21" },
    },
});
return 0;
