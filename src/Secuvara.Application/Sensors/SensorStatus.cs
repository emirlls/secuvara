using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <param name="Sources">As last reported, so they are out of date while the sensor is lost.</param>
public sealed record SensorStatus(
    SensorState State,
    SoftwareVersion? Version,
    DateTimeOffset? LastSeenAtUtc,
    IReadOnlyList<SourceHealth> Sources);
