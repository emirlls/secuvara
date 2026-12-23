namespace Secuvara.Sensor.Network;

/// <summary>The table in which the operating system remembers the hardware addresses of its neighbors (ARP).</summary>
public interface INeighborTable
{
    IReadOnlyList<NetworkNeighbor> Read();
}

/// <param name="Interface">The name of the network interface, as .NET reports it.</param>
/// <param name="Address">An IPv4 address.</param>
/// <param name="Mac">Two hexadecimal digits for every byte, separated by colons.</param>
public sealed record NetworkNeighbor(string Interface, string Address, string Mac);
