using Secuvara.Sensor.Network;

namespace Secuvara.Sensor.Linux;

internal sealed class ProcNeighborTable : INeighborTable
{
    public IReadOnlyList<NetworkNeighbor> Read() => ArpTableParser.Parse(File.ReadLines("/proc/net/arp"));
}
