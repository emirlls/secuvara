using Secuvara.Domain.Devices;
using Secuvara.Domain.Events;
using Secuvara.Domain.Sensors;
using Secuvara.Server.Ipc;

namespace Secuvara.Server.Devices;

/// <summary>Turns messages of routers and firewalls into events. Not safe for concurrent use.</summary>
internal sealed class DeviceEvents
{
    public const string Source = "syslog/devices";

    private const int MaxRemembered = 20_000;

    // Otherwise a flood would fill the database with copies of one fact.
    private static readonly TimeSpan s_repeatAfter = TimeSpan.FromMinutes(5);

    private readonly Dictionary<(string Device, DeviceFact Fact), DateTimeOffset> _refused = [];

    /// <param name="device">What the device is called.</param>
    /// <param name="message">What it sent.</param>
    /// <param name="now">When it arrived. The clocks of such devices are often wrong.</param>
    public SecurityEvent? Read(string device, string message, DateTimeOffset now)
    {
        if (DeviceMessage.Read(message) is not { } fact || IsRepetition(device, fact, now))
        {
            return null;
        }

        var id = Guid.CreateVersion7();

        return new SecurityEvent
        {
            Id = id,
            SensorId = JoinedSensor.LocalId,
            Type = fact.Type,
            OccurredAtUtc = now,
            ObservedAtUtc = now,
            Source = Source,
            // Messages have no number, and two of them can be equal.
            SourceRef = $"{device}#{id}",
            Host = device,
            SourceIp = fact.SourceIp,
            User = fact.User is null ? null : SensorEventReader.Clean(fact.User),
            Target = fact.Port,
            Excerpt = SensorEventReader.Clean(message),
        };
    }

    private bool IsRepetition(string device, DeviceFact fact, DateTimeOffset now)
    {
        // Every login counts.
        if (fact.Type != EventTypes.ConnectionBlocked)
        {
            return false;
        }

        if (_refused.TryGetValue((device, fact), out var last) && now - last < s_repeatAfter)
        {
            return true;
        }

        // Attackers can invent addresses. Forgetting only means that something is reported twice.
        if (_refused.Count >= MaxRemembered)
        {
            _refused.Clear();
        }

        _refused[(device, fact)] = now;
        return false;
    }
}
