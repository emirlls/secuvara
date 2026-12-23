#:project ../../src/Secuvara.Contracts/Secuvara.Contracts.csproj

// Plays the sensor for the browser tests: reports an attack whose log text tries to run scripts.

using Google.Protobuf.WellKnownTypes;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

const string Attack = "<img src=x onerror=\"window.attacked=true\"><script>window.attacked=true</script>";

using var channel = IpcChannel.Create(IpcEndpoint.FromEnvironment());
var start = DateTime.UtcNow.AddMinutes(-1);
var request = new SendEventsRequest { Source = "journal/sshd", Host = "server-1", Position = "1" };

request.Events.AddRange(Enumerable.Range(0, 12).Select(i => new Event
{
    Type = "auth.failure",
    OccurredAt = start.AddSeconds(i).ToTimestamp(),
    SourceRef = $"{i}",
    SourceIp = "203.0.113.7",
    User = i == 0 ? "<b>root</b>" : "root",
    Excerpt = $"Failed password for {Attack} from 203.0.113.7 port {50000 + i}",
}));

await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(request);
