using System.Diagnostics;
using System.Net;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Blocking;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Blocking;
using Health = Secuvara.Domain.Sensors;
using V1 = Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

/// <summary>Translates messages about blocked addresses.</summary>
internal static class BlockMapping
{
    /// <exception cref="RpcException">The sensor reports nonsense.</exception>
    public static SensorBlocking Read(V1.HeartbeatRequest request, IPAddress? connectedFrom) =>
        request.BlockedAddresses.Count <= AddressBlocks.MaxBlocks
        && request.BlockedAddresses.All(address => IPAddress.TryParse(address, out _))
            ? new SensorBlocking(ToState(request.Blocking), [.. request.BlockedAddresses], connectedFrom)
            : throw new RpcException(new Status(StatusCode.InvalidArgument, "The blocked addresses are not valid."));

    public static V1.Block ToOrder(AddressBlock block, DateTimeOffset now) => new()
    {
        Address = block.Address,
        Remaining = (block.ExpiresAtUtc - now).ToDuration(),
    };

    public static V1.BlockedAddress ToMessage(AddressBlock block, IReadOnlyList<string> machines) => new()
    {
        Address = block.Address,
        CreatedBy = block.CreatedBy,
        ExpiresAt = block.ExpiresAtUtc.ToTimestamp(),
        Machines = { machines },
    };

    public static V1.BlockingMachine ToMessage(WatchedMachine machine) => new()
    {
        Name = machine.Name,
        State = machine.Status.Blocking?.State switch
        {
            null or Health.BlockingState.NotAllowed => V1.BlockingState.TurnedOff,
            Health.BlockingState.Working => V1.BlockingState.Working,
            Health.BlockingState.NoFirewall => V1.BlockingState.NoFirewall,
            Health.BlockingState.Failed => V1.BlockingState.Failed,
            _ => throw new UnreachableException(),
        },
        IsConnected = machine.Status.State == Health.SensorState.Connected,
    };

    public static V1.AddBlockResult ToMessage(BlockError error) => error switch
    {
        BlockError.None => V1.AddBlockResult.Added,
        BlockError.InvalidAddress => V1.AddBlockResult.InvalidAddress,
        BlockError.InvalidDuration => V1.AddBlockResult.InvalidDuration,
        BlockError.Internal => V1.AddBlockResult.Internal,
        BlockError.Own => V1.AddBlockResult.Own,
        BlockError.Trusted => V1.AddBlockResult.Trusted,
        BlockError.TooMany => V1.AddBlockResult.TooMany,
        _ => throw new UnreachableException(),
    };

    // A sensor of an older version says nothing.
    private static Health.BlockingState ToState(V1.BlockingState state) => state switch
    {
        V1.BlockingState.Working => Health.BlockingState.Working,
        V1.BlockingState.NoFirewall => Health.BlockingState.NoFirewall,
        V1.BlockingState.Failed => Health.BlockingState.Failed,
        _ => Health.BlockingState.NotAllowed,
    };
}
