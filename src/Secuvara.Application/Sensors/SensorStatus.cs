using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

/// <param name="State">Whether the sensor is there.</param>
/// <param name="Version">The version that it reported.</param>
/// <param name="LastSeenAtUtc">When it reported last.</param>
/// <param name="Sources">As last reported, so they are out of date while the sensor is lost.</param>
/// <param name="ClockDifference">How far its clock is ahead of the clock of the server.</param>
/// <param name="Blocking">What it does about blocked addresses, or null before it reported.</param>
public sealed record SensorStatus(
    SensorState State,
    SoftwareVersion? Version,
    DateTimeOffset? LastSeenAtUtc,
    IReadOnlyList<SourceHealth> Sources,
    TimeSpan ClockDifference = default,
    SensorBlocking? Blocking = null)
{
    private static readonly TimeSpan s_clockTolerance = TimeSpan.FromMinutes(1);

    /// <summary>Whether the times of what this machine reports are misleading.</summary>
    public bool IsClockWrong => ClockDifference.Duration() > s_clockTolerance;
}
