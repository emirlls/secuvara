using System.Net;
using System.Net.Sockets;
using Grpc.Core;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Network;
using Neighbor = Secuvara.Domain.Network.Neighbor;

namespace Secuvara.Server.Ipc;

/// <summary>Checks what the sensor says about the network.</summary>
internal static class NeighborReader
{
    private const int MaxNeighbors = 5000;

    public static IReadOnlyCollection<Neighbor> Read(ReportNetworkRequest request) =>
        request.Neighbors.Count > MaxNeighbors
            ? throw Invalid($"At most {MaxNeighbors} neighbors can be reported at once.")
            : [.. request.Neighbors.Select(Read).DistinctBy(neighbor => (neighbor.Interface, neighbor.Address))];

    private static Neighbor Read(Contracts.Ipc.V1.Neighbor message)
    {
        if (!IPAddress.TryParse(message.Address, out var address) || address.AddressFamily != AddressFamily.InterNetwork)
        {
            throw Invalid("The address of a neighbor is not valid.");
        }

        return HardwareAddress.Normalize(message.Mac) is { } mac
            ? new Neighbor(SensorEventReader.Clean(message.Interface), address.ToString(), mac, message.IsGateway)
            : throw Invalid("The hardware address of a neighbor is not valid.");
    }

    private static RpcException Invalid(string message) => new(new Status(StatusCode.InvalidArgument, message));
}
