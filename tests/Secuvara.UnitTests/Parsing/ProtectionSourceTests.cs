using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;
using Incident = Secuvara.Domain.Incidents.Incident;

namespace Secuvara.UnitTests.Parsing;

/// <summary>Reports an antivirus protection that stays off, not only the moment it is turned off.</summary>
public sealed class ProtectionSourceTests
{
    private DateTimeOffset _now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_protection_that_was_already_off_at_the_start_is_reported()
    {
        var start = _now;

        var off = Assert.Single(Pass(new ProtectionWatch(null), isOn: false, TimeSpan.FromMinutes(20)));

        Assert.Equal(CollectedEventTypes.ProtectionDisabled, off.Type);
        Assert.Equal("real-time-protection", off.Target);
        Assert.Equal(start + ProtectionWatch.Patience, off.OccurredAtUtc);
    }

    [Fact]
    public void A_short_break_is_not_reported()
    {
        var watch = new ProtectionWatch(null);

        Assert.Empty(Pass(watch, isOn: false, TimeSpan.FromMinutes(10)));
        Assert.Empty(Pass(watch, isOn: true, TimeSpan.FromMinutes(1)));
        Assert.Empty(Pass(watch, isOn: false, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void A_protection_that_stays_off_is_reported_often_enough_for_one_incident()
    {
        var events = Pass(new ProtectionWatch(null), isOn: false, TimeSpan.FromHours(49));

        Assert.Equal(5, events.Count);
        Assert.Equal(5, events.Select(e => e.SourceRef).Distinct().Count());
        // Otherwise, every reminder would open an incident of its own and send another mail.
        Assert.All(
            events.Zip(events.Skip(1)),
            pair => Assert.True(pair.Second.OccurredAtUtc - pair.First.OccurredAtUtc < Incident.CorrelationWindow));
    }

    [Fact]
    public void A_restart_does_not_repeat_the_report()
    {
        var watch = new ProtectionWatch(null);
        Assert.Single(Pass(watch, isOn: false, TimeSpan.FromHours(1)));

        Assert.Empty(Pass(new ProtectionWatch(watch.Position), isOn: false, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void After_it_was_on_again_the_next_time_is_reported_too()
    {
        var watch = new ProtectionWatch(null);
        Assert.Single(Pass(watch, isOn: false, TimeSpan.FromHours(1)));
        Assert.Empty(Pass(watch, isOn: true, TimeSpan.FromMinutes(1)));

        Assert.Single(Pass(new ProtectionWatch(watch.Position), isOn: false, TimeSpan.FromHours(1)));
    }

    [Fact]
    public async Task A_machine_that_Defender_does_not_protect_is_not_reported()
    {
        var source = Create(() => ProtectionState.NotInCharge);

        var exception = await Assert.ThrowsAsync<LogSourceException>(
            async () => await source.ReadAsync(null, Token).GetAsyncEnumerator(Token).MoveNextAsync());

        Assert.Equal(SourceState.NotConfigured, exception.State);
    }

    [Fact]
    public async Task The_server_gets_the_report_and_the_position()
    {
        var source = Create(() => ProtectionState.Off);
        await using var batches = source.ReadAsync(
            "2026-12-20T10:00:00.0000000+00:00", Token).GetAsyncEnumerator(Token);

        Assert.True(await batches.MoveNextAsync());

        Assert.Single(batches.Current.Events);
        Assert.StartsWith("20", batches.Current.Position, StringComparison.Ordinal);
        Assert.NotEqual("2026-12-20T10:00:00.0000000+00:00", batches.Current.Position);
    }

    private static ProtectionSource Create(Func<ProtectionState> find) =>
        new("protection/test", find, TimeProvider.System) { Interval = TimeSpan.FromMilliseconds(20) };

    /// <summary>Checks once a minute for this long.</summary>
    private List<CollectedEvent> Pass(ProtectionWatch watch, bool isOn, TimeSpan duration)
    {
        List<CollectedEvent> events = [];

        for (var end = _now + duration; _now < end; _now += TimeSpan.FromMinutes(1))
        {
            if (watch.Check(isOn, _now) is { } found)
            {
                events.Add(found);
            }
        }

        return events;
    }
}
