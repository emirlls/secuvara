using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Sensors;

public sealed class VisibilityCheckTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly SensorMonitor _monitor;
    private readonly VisibilityCheck _check;

    public VisibilityCheckTests()
    {
        _monitor = new SensorMonitor(_time);
        _check = new VisibilityCheck(_monitor, _time);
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

        Assert.Contains("journal", Assert.Single(_check.FindNewProblems()), StringComparison.Ordinal);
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

    private void Heartbeat(SourceState state)
    {
        Assert.True(SoftwareVersion.TryParse("1.0.0", out var version));
        _monitor.RecordHeartbeat(version, [new SourceHealth("journal", state)]);
    }
}
