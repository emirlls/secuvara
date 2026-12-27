using System.Collections.Concurrent;
using System.Net;
using Secuvara.Contracts.Startup;

namespace Secuvara.Server.Devices;

/// <summary>Knows the routers and firewalls that may send messages, and when they last did. Safe for concurrent use.</summary>
internal sealed class DeviceDirectory(DeviceListening? listening)
{
    private readonly ConcurrentDictionary<IPAddress, DateTimeOffset> _lastMessages = new();

    /// <summary>Whether messages can arrive at all.</summary>
    public bool IsListening { get; set; }

    /// <summary>Returns the name, or null for an address that nobody listed.</summary>
    public string? RecordMessage(IPAddress address, DateTimeOffset now)
    {
        if (listening?.Names.GetValueOrDefault(address) is not { } name)
        {
            return null;
        }

        _lastMessages[address] = now;
        return name;
    }

    public IReadOnlyList<DeviceStatus> GetDevices() =>
    [
        .. (listening?.Names ?? new Dictionary<IPAddress, string>())
            .OrderBy(device => device.Value, StringComparer.OrdinalIgnoreCase)
            .Select(device => new DeviceStatus(
                device.Value,
                $"{device.Key}",
                _lastMessages.TryGetValue(device.Key, out var time) ? time : null)),
    ];
}

/// <param name="Name">What it is called in incidents.</param>
/// <param name="Address">Where its messages come from.</param>
/// <param name="LastMessageAtUtc">Null when it has not sent anything since the server started.</param>
internal sealed record DeviceStatus(string Name, string Address, DateTimeOffset? LastMessageAtUtc);
