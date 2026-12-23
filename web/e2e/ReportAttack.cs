#:project ../../src/Secuvara.Contracts/Secuvara.Contracts.csproj

// Plays the sensor for the browser tests: reports an attack whose log text tries to run scripts, and a network.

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

request.Events.Add(new Event
{
    Type = "auth.success",
    OccurredAt = start.AddSeconds(20).ToTimestamp(),
    SourceRef = "20",
    SourceIp = "203.0.113.7",
    User = "root",
    Excerpt = "Accepted password for root from 203.0.113.7 port 50020",
});

var change = new SendEventsRequest { Source = "journal/accounts", Host = "server-1", Position = "1" };
change.Events.Add(new Event
{
    Type = "account.administrator-added",
    OccurredAt = start.AddSeconds(40).ToTimestamp(),
    SourceRef = "1",
    User = "root",
    Target = "mallory",
    Excerpt = "add 'mallory' to group 'sudo' (by root)",
});

var sensor = new SensorGateway.SensorGatewayClient(channel);
await sensor.SendEventsAsync(request);
await sensor.SendEventsAsync(change);
await sensor.ReportNetworkAsync(new ReportNetworkRequest
{
    Host = "server-1",
    Neighbors =
    {
        new Neighbor { Interface = "eth0", Address = "192.168.1.1", Mac = "00:00:5e:00:01:01", IsGateway = true },
        new Neighbor { Interface = "eth0", Address = "192.168.1.20", Mac = "02:00:00:00:00:20" },
    },
});
