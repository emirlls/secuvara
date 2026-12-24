using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Sensors;

public sealed class VisibilityCheckTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly SensorMonitor _monitor;
    private readonly SensorDirectory _directory;
    private readonly VisibilityCheck _check;

    public VisibilityCheckTests()
    {
        _monitor = new SensorMonitor(_time);
        _directory = new SensorDirectory(_monitor);
        _check = new VisibilityCheck(_directory, _time);
    }

    [Fact]
    public void The_sensor_gets_time_to_connect_after_a_start() => Assert.Empty(_check.FindNewProblems());

    [Fact]
    public void A_sensor_that_never_connects_is_a_problem()
    {
        _time.Advance(VisibilityCheck.StartupGracePeriod + TimeSpan.FromSeconds(1));

        Assert.Single(_check.FindNewProblems());
    }

    [Fact]
    public void A_working_source_is_no_problem()
    {
        Heartbeat(SourceState.Working);

        Assert.Empty(_check.FindNewProblems());
    }

    [Theory]
    [InlineData(SourceState.PermissionDenied)]
    [InlineData(SourceState.NotFound)]
    [InlineData(SourceState.Failed)]
    public void An_unreadable_source_is_a_problem(SourceState state)
    {
        Heartbeat(state);

        Assert.Contains("journal", Assert.Single(_check.FindNewProblems()).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_lost_sensor_is_a_problem()
    {
        Heartbeat(SourceState.Working);
        _time.Advance(SensorHealth.GracePeriod * 2);

        Assert.Single(_check.FindNewProblems());
    }

    [Fact]
    public void A_problem_is_new_until_it_was_reported()
    {
        Heartbeat(SourceState.Failed);

        Assert.Single(_check.FindNewProblems());
        var problems = _check.FindNewProblems();
        Assert.Single(problems);
        _check.MarkReported(problems);

        Assert.Empty(_check.FindNewProblems());
    }

    [Fact]
    public void A_problem_that_comes_back_is_new_again()
    {
        Heartbeat(SourceState.Failed);
        _check.MarkReported(_check.FindNewProblems());
        Heartbeat(SourceState.Working);
        _check.FindNewProblems();
        Heartbeat(SourceState.Failed);

        Assert.Single(_check.FindNewProblems());
    }

    [Fact]
    public void Every_machine_has_problems_of_its_own()
    {
        Join("web-1");
        Heartbeat(SourceState.Failed);
        Heartbeat(SourceState.Failed, sensorId: 1);

        var problems = _check.FindNewProblems();

        Assert.Equal([SensorDirectory.LocalName, "web-1"], problems.Select(problem => problem.Host));
        _check.MarkReported(problems);
        _time.Advance(SensorHealth.GracePeriod * 2);
        Heartbeat(SourceState.Failed);
        Assert.Equal(new VisibilityProblem("web-1", "Sensor: ConnectionLost"), Assert.Single(_check.FindNewProblems()));
    }

    [Fact]
    public void A_sensor_gets_time_to_connect_after_it_joined()
    {
        _time.Advance(VisibilityCheck.StartupGracePeriod * 2);
        Heartbeat(SourceState.Working);
        Join("web-1");
        Assert.Empty(_check.FindNewProblems());

        _time.Advance(VisibilityCheck.StartupGracePeriod * 2);
        Heartbeat(SourceState.Working);

        Assert.Equal("web-1", Assert.Single(_check.FindNewProblems()).Host);
    }

    private void Join(string name) => _directory.Replace(
        [new JoinedSensor { Id = 1, Name = name, Fingerprint = "AB", JoinedAtUtc = _time.GetUtcNow() }]);

    private void Heartbeat(SourceState state, long sensorId = JoinedSensor.LocalId)
    {
        Assert.True(SoftwareVersion.TryParse("1.0.0", out var version));
        _monitor.RecordHeartbeat(sensorId, version, [new SourceHealth("journal", state)]);
    }
}
