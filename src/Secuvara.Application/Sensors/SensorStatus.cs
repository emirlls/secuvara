using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

public sealed record SensorStatus(SensorState State, SoftwareVersion? Version, DateTimeOffset? LastSeenAtUtc);
