using System.Net;
using Secuvara.Contracts.Remote;
using Secuvara.Server.Panel;

namespace Secuvara.Server.Sensors;

/// <summary>
/// The section "sensors" of the startup file: where sensors on other machines connect. Without an
/// address, nobody can.
/// </summary>
internal sealed record SensorListenerOptions
{
    public string? Address { get; init; }

    public int Port { get; init; } = ServerAddress.DefaultPort;

    /// <summary>Returns null when only this machine is watched.</summary>
    public IPAddress? GetAddress()
    {
        if (string.IsNullOrWhiteSpace(Address))
        {
            return null;
        }

        if (!IPAddress.TryParse(Address, out var address))
        {
            throw new InvalidStartupFileException($"'{Address}' is not an IP address.");
        }

        return Port is >= 0 and <= ushort.MaxValue
            ? address
            : throw new InvalidStartupFileException($"{Port} is not a valid port.");
    }
}
