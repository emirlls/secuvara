using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Sensors;

public sealed class SensorMonitorTests
{
    private static readonly SourceHealth[] s_sources = [new("journal", SourceState.Working)];

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly SensorMonitor _monitor;

    public SensorMonitorTests() => _monitor = new SensorMonitor(_time);

    [Fact]
    public void Reports_no_details_before_the_first_heartbeat() =>
        Assert.Equal(new SensorStatus(SensorState.NeverConnected, null, null, []), _monitor.GetStatus(JoinedSensor.LocalId));

    [Fact]
    public void Reports_the_version_and_receive_time_of_the_last_heartbeat()
    {
        _monitor.RecordHeartbeat(JoinedSensor.LocalId, Version("1.0.0"), s_sources);
        _time.Advance(TimeSpan.FromSeconds(5));
        _monitor.RecordHeartbeat(JoinedSensor.LocalId, Version("1.1.0"), s_sources);

        Assert.Equal(
            new SensorStatus(SensorState.Connected, Version("1.1.0"), _time.GetUtcNow(), s_sources),
            _monitor.GetStatus(JoinedSensor.LocalId));
    }

    [Fact]
    public void Keeps_the_last_known_details_when_the_sensor_is_lost()
    {
        var seenAt = _time.GetUtcNow();
        _monitor.RecordHeartbeat(JoinedSensor.LocalId, Version("1.0.0"), s_sources);
        _time.Advance(SensorHealth.GracePeriod + TimeSpan.FromSeconds(1));

        Assert.Equal(new SensorStatus(SensorState.Lost, Version("1.0.0"), seenAt, s_sources), _monitor.GetStatus(JoinedSensor.LocalId));
    }

    [Fact]
    public void Recovers_when_a_lost_sensor_reports_again()
    {
        _monitor.RecordHeartbeat(JoinedSensor.LocalId, Version("1.0.0"), s_sources);
        _time.Advance(SensorHealth.GracePeriod * 2);
        _monitor.RecordHeartbeat(JoinedSensor.LocalId, Version("1.0.0"), s_sources);

        Assert.Equal(SensorState.Connected, _monitor.GetStatus(JoinedSensor.LocalId).State);
    }

    private static SoftwareVersion Version(string value) =>
        SoftwareVersion.TryParse(value, out var version) ? version : throw new ArgumentException(value);
}
