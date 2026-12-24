namespace Secuvara.Domain.Network;

/// <summary>A device that was seen in the network, and what is remembered about it.</summary>
public sealed class NetworkDevice
{
    private NetworkDevice()
    {
    }

    /// <summary>The sensor that sees it.</summary>
    public long SensorId { get; private set; }

    public string Interface { get; private set; } = null!;

    public string Address { get; private set; } = null!;

    public string Mac { get; private set; } = null!;

    /// <summary>The hardware address that was seen first.</summary>
    public string FirstMac { get; private set; } = null!;

    public string? PreviousMac { get; private set; }

    public bool IsGateway { get; private set; }

    public DateTimeOffset FirstSeenAtUtc { get; private set; }

    public DateTimeOffset LastSeenAtUtc { get; private set; }

    /// <summary>When the hardware address changed last.</summary>
    public DateTimeOffset? ChangedAtUtc { get; private set; }

    /// <summary>The unexpected hardware address that was already reported.</summary>
    public string? ReportedMac { get; internal set; }

    /// <summary>Whether it uses the hardware address of a gateway without being one.</summary>
    public bool SharesGatewayMac { get; internal set; }

    internal static NetworkDevice Discover(long sensorId, Neighbor neighbor, DateTimeOffset now) => new()
    {
        SensorId = sensorId,
        Interface = neighbor.Interface,
        Address = neighbor.Address,
        Mac = neighbor.Mac,
        FirstMac = neighbor.Mac,
        IsGateway = neighbor.IsGateway,
        FirstSeenAtUtc = now,
        LastSeenAtUtc = now,
    };

    /// <summary>Returns whether the hardware address changed.</summary>
    internal bool Update(Neighbor neighbor, DateTimeOffset now)
    {
        LastSeenAtUtc = now;
        IsGateway = neighbor.IsGateway;

        if (neighbor.Mac == Mac)
        {
            return false;
        }

        PreviousMac = Mac;
        Mac = neighbor.Mac;
        ChangedAtUtc = now;
        return true;
    }
}
