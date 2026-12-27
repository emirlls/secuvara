using System.Net;
using Secuvara.Application.Detection;
using Secuvara.Contracts.Startup;
using Secuvara.Domain.Events;
using Secuvara.Server.Devices;

namespace Secuvara.Server.Demo;

/// <summary>The router and the firewall that seem to send messages. The demo opens no port for them.</summary>
internal static class DemoDevices
{
    private const string Firewall = "firewall-1";

    private static readonly Dictionary<IPAddress, string> s_names = new()
    {
        [IPAddress.Parse("192.0.2.1")] = "router-1",
        [IPAddress.Parse("192.0.2.2")] = Firewall,
    };

    public static DeviceDirectory CreateDirectory() =>
        new(new DeviceListening(new IPEndPoint(IPAddress.Loopback, 0), s_names)) { IsListening = true };

    public static void SendMessages(DeviceDirectory directory, DateTimeOffset now)
    {
        foreach (var address in s_names.Keys)
        {
            directory.RecordMessage(address, now);
        }
    }

    /// <summary>What the firewall writes about a port scan, read like a message of a real one.</summary>
    public static DemoBatch RefuseScan(DateTimeOffset at, string ip)
    {
        var reader = new DeviceEvents();

        return new DemoBatch(
            EventSource.Local(DeviceEvents.Source),
            [
                .. Enumerable.Range(0, 14)
                    .Select(i => reader.Read(
                        Firewall,
                        $"<4>kernel: [WAN_LOCAL-default-D]IN=eth0 OUT= SRC={ip} DST=192.0.2.2 PROTO=TCP SPT={40000 + i} DPT={20 + (i * 3)} SYN",
                        at.AddSeconds(i)))
                    .OfType<SecurityEvent>(),
            ]);
    }
}
