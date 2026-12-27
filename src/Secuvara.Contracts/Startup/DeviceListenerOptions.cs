using System.Net;
using System.Text.RegularExpressions;

namespace Secuvara.Contracts.Startup;

/// <summary>
/// The section "devices" of the startup file: where routers and firewalls send their messages to
/// (syslog over UDP). Without an address, nobody can.
/// </summary>
public sealed partial record DeviceListenerOptions
{
    /// <summary>The usual port is 514, which on Linux only root may open.</summary>
    public const int DefaultPort = 5514;

    public string? Address { get; init; }

    public int Port { get; init; } = DefaultPort;

    /// <summary>The devices whose messages are read. All others are ignored.</summary>
    public IReadOnlyList<DeviceOptions> From { get; init; } = [];

    /// <summary>Returns null when no device is listened to.</summary>
    /// <exception cref="InvalidStartupFileException">The section contains a mistake.</exception>
    public DeviceListening? Read()
    {
        if (string.IsNullOrWhiteSpace(Address))
        {
            return From.Count == 0
                ? null
                : throw new InvalidStartupFileException("'devices' needs an 'address' of this machine to listen on.");
        }

        if (!IPAddress.TryParse(Address, out var address))
        {
            throw new InvalidStartupFileException($"'{Address}' is not an IP address.");
        }

        if (Port is < 0 or > ushort.MaxValue)
        {
            throw new InvalidStartupFileException($"{Port} is not a valid port.");
        }

        if (From.Count == 0)
        {
            throw new InvalidStartupFileException("'devices' needs a list 'from' of the devices to listen to.");
        }

        var devices = From.Select(Read).ToDictionary(device => device.Address, device => device.Name);

        return new DeviceListening(new IPEndPoint(address, Port), devices);
    }

    private (IPAddress Address, string Name) Read(DeviceOptions device)
    {
        if (!IPAddress.TryParse(device.Address, out var address))
        {
            throw new InvalidStartupFileException($"'{device.Address}' is not an IP address.");
        }

        if (!NamePattern().IsMatch(device.Name ?? string.Empty))
        {
            throw new InvalidStartupFileException(
                $"The device {device.Address} needs a 'name' of letters, digits, dots, hyphens and underscores.");
        }

        return From.Count(other => string.Equals(other.Name, device.Name, StringComparison.OrdinalIgnoreCase)
            || (IPAddress.TryParse(other.Address, out var otherAddress) && otherAddress.Equals(address))) > 1
            ? throw new InvalidStartupFileException($"The device '{device.Name}' or its address is listed twice.")
            : (address, device.Name!);
    }

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,63}\z")]
    private static partial Regex NamePattern();
}

public sealed record DeviceOptions
{
    public string? Address { get; init; }

    /// <summary>What it is called in incidents.</summary>
    public string? Name { get; init; }
}

/// <param name="Endpoint">Where to listen.</param>
/// <param name="Names">What the devices are called, by their address.</param>
public sealed record DeviceListening(IPEndPoint Endpoint, IReadOnlyDictionary<IPAddress, string> Names);
