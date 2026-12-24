using Secuvara.Domain.Events;

namespace Secuvara.Domain.Network;

/// <summary>Compares what the network of one sensor looks like with what is known about it.</summary>
/// <param name="sensorId">The sensor.</param>
/// <param name="devices">What it saw before.</param>
/// <param name="approvals">Approvals for all sensors, because several can be in the same network.</param>
public sealed class NetworkMap(
    long sensorId, IEnumerable<NetworkDevice> devices, IReadOnlyCollection<GatewayApproval> approvals)
{
    private readonly Dictionary<(string Interface, string Address), NetworkDevice> _devices =
        devices.ToDictionary(device => (device.Interface, device.Address));

    public IReadOnlyCollection<NetworkDevice> Devices => _devices.Values;

    /// <summary>Returns null for a device that is not a gateway.</summary>
    public GatewayState? StateOf(NetworkDevice device)
    {
        if (!device.IsGateway)
        {
            return null;
        }

        var approved = approvals.Where(approval => approval.Address == device.Address).ToList();

        // Hardware for the same address elsewhere says nothing: many networks have a gateway at 192.168.1.1.
        return approved.Exists(approval => approval.Mac == device.Mac) ? GatewayState.Approved
            : !approved.Exists(approval => approval.SensorId == sensorId) && device.Mac == device.FirstMac ? GatewayState.AwaitingApproval
            : GatewayState.Unexpected;
    }

    /// <summary>Takes over the current neighbors and returns what is remarkable about them.</summary>
    public IReadOnlyList<NetworkChange> Observe(IReadOnlyCollection<Neighbor> neighbors, DateTimeOffset now)
    {
        List<NetworkChange> changes = [];
        var gateways = neighbors.Where(neighbor => neighbor.IsGateway).ToLookup(gateway => (gateway.Interface, gateway.Mac));

        foreach (var neighbor in neighbors)
        {
            var key = (neighbor.Interface, neighbor.Address);
            var hasMoved = false;

            if (_devices.TryGetValue(key, out var device))
            {
                hasMoved = device.Update(neighbor, now);
            }
            else
            {
                device = _devices[key] = NetworkDevice.Discover(sensorId, neighbor, now);
            }

            var state = StateOf(device);

            // Approved gateways take turns on purpose.
            if (hasMoved && state != GatewayState.Approved)
            {
                changes.Add(Describe(EventTypes.AddressChanged, device));
            }

            if (state != GatewayState.Unexpected)
            {
                device.ReportedMac = null;
            }
            else if (device.ReportedMac != device.Mac)
            {
                device.ReportedMac = device.Mac;
                changes.Add(Describe(EventTypes.GatewayChanged, device));
            }

            var twin = neighbor.IsGateway ? null : gateways[(neighbor.Interface, neighbor.Mac)].FirstOrDefault();

            if (twin is not null && !device.SharesGatewayMac)
            {
                changes.Add(new NetworkChange(
                    EventTypes.GatewayShared,
                    device.Address,
                    device.Mac,
                    $"{device.Address} = {twin.Address}: {device.Mac} ({device.Interface})"));
            }

            device.SharesGatewayMac = twin is not null;
        }

        return changes;
    }

    private static NetworkChange Describe(string type, NetworkDevice device)
    {
        var before = device.PreviousMac is null ? string.Empty : $"{device.PreviousMac} -> ";
        return new NetworkChange(type, device.Address, device.Mac, $"{device.Address}: {before}{device.Mac} ({device.Interface})");
    }
}
