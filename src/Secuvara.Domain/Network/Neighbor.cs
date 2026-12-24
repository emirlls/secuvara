namespace Secuvara.Domain.Network;

/// <summary>Another device in the same network segment, as the operating system knows it.</summary>
public sealed record Neighbor(string Interface, string Address, string Mac, bool IsGateway);

/// <summary>Hardware that a person allowed for a gateway. A gateway with a backup has several.</summary>
/// <param name="SensorId">The sensor for whose gateway it was allowed.</param>
/// <param name="Address">The address of the gateway.</param>
/// <param name="Mac">The hardware.</param>
/// <param name="ApprovedBy">Who allowed it.</param>
/// <param name="ApprovedAtUtc">When it was allowed.</param>
public sealed record GatewayApproval(long SensorId, string Address, string Mac, string ApprovedBy, DateTimeOffset ApprovedAtUtc);

/// <param name="Type">One of the event types.</param>
/// <param name="Address">The address that is affected.</param>
/// <param name="Mac">The hardware that answers for it now.</param>
/// <param name="Description">What was seen, for the evidence.</param>
public sealed record NetworkChange(string Type, string Address, string Mac, string Description);

public enum GatewayState
{
    /// <summary>Has not changed since it was first seen, but nobody confirmed that it is the right one.</summary>
    AwaitingApproval,
    Approved,

    /// <summary>Uses hardware that is neither approved nor the first that was seen.</summary>
    Unexpected,
}
