using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Secuvara.Sensor.Network;

namespace Secuvara.Sensor.Windows;

/// <summary>Reads the same table as <c>arp -a</c>.</summary>
internal sealed partial class IpHelperNeighborTable : INeighborTable
{
    private const int Success = 0;
    private const int InsufficientBuffer = 122;
    private const int NoData = 232;
    private const int MaxAttempts = 5;
    private const int EthernetAddressLength = 6;
    private const byte GroupBit = 1;

    private enum EntryType
    {
        Dynamic = 3,
        Static = 4,
    }

    public IReadOnlyList<NetworkNeighbor> Read()
    {
        var names = FindInterfaceNames();

        return
        [
            .. from row in ReadRows()
               where row.Type is EntryType.Dynamic or EntryType.Static && row.AddressLength == EthernetAddressLength
               let mac = BitConverter.GetBytes(row.HardwareAddress).AsSpan(0, EthernetAddressLength).ToArray()
               // Groups such as multicast have fixed entries, and unanswered questions have empty ones.
               where (mac[0] & GroupBit) == 0 && mac.Any(part => part != 0)
               where names.ContainsKey(row.InterfaceIndex)
               select new NetworkNeighbor(
                   names[row.InterfaceIndex],
                   new IPAddress(row.Address).ToString(),
                   string.Join(':', mac.Select(part => part.ToString("x2", null)))),
        ];
    }

    private static Dictionary<int, string> FindInterfaceNames() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(network => network.Supports(NetworkInterfaceComponent.IPv4))
        .ToDictionary(network => network.GetIPProperties().GetIPv4Properties().Index, network => network.Name);

    private static Row[] ReadRows()
    {
        var size = 0;

        // The table may grow between asking for its size and reading it.
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var buffer = new byte[size];
            var result = GetIpNetTable(buffer, ref size, order: false);

            switch (result)
            {
                case Success:
                    var count = MemoryMarshal.Read<int>(buffer);
                    return MemoryMarshal.Cast<byte, Row>(buffer.AsSpan(sizeof(int)))[..count].ToArray();
                case NoData:
                    return [];
                case InsufficientBuffer:
                    break;
                default:
                    throw new Win32Exception(result);
            }
        }

        throw new Win32Exception(InsufficientBuffer);
    }

    [LibraryImport("iphlpapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int GetIpNetTable(
        [Out] byte[] table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order);

    /// <summary>MIB_IPNETROW</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private readonly struct Row
    {
        public readonly int InterfaceIndex;
        public readonly int AddressLength;
        public readonly ulong HardwareAddress;
        public readonly uint Address;
        public readonly EntryType Type;
    }
}
