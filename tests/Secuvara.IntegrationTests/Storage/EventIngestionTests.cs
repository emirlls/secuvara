using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Blocking;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Testing;
using Secuvara.Application.Threats;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Infrastructure;

namespace Secuvara.IntegrationTests.Storage;

public sealed class EventIngestionTests : IAsyncLifetime
{
    private const string Source = "journal";

    private static readonly EventSource s_source = EventSource.Local(Source);

    private static readonly DateTimeOffset s_start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _directory = Directory.CreateTempSubdirectory("scv-").FullName;
    private readonly FakeTimeProvider _time = new(s_start);
    private ServiceProvider _services = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private EventIngestion Ingestion => _services.GetRequiredService<EventIngestion>();

    private IIncidentReader Incidents => _services.GetRequiredService<IIncidentReader>();

    public async ValueTask InitializeAsync() => await StartAsync();

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task An_attack_becomes_an_incident_with_its_evidence()
    {
        await IngestAsync("p1", Failures(0, 10));

        var summary = Assert.Single(await Incidents.ListAsync(10, Token));
        var details = await Incidents.FindAsync(summary.Incident.Id, Token);

        Assert.Equal(1, summary.Incident.Id);
        Assert.Equal(["AUTH-001"], summary.RuleIds);
        Assert.Equal(Severity.Medium, summary.Incident.Severity);
        Assert.Equal(10, details!.Evidence.Count);
        Assert.Equal(s_start, details.Incident.FirstSeenAtUtc);
    }

    [Fact]
    public async Task A_guessed_password_escalates_the_same_incident()
    {
        await IngestAsync("p1", Failures(0, 10));
        await IngestAsync("p2", [Event(10, EventTypes.AuthenticationSuccess)]);

        var summary = Assert.Single(await Incidents.ListAsync(10, Token));

        Assert.Equal(["AUTH-003", "AUTH-001"], summary.RuleIds);
        Assert.Equal(Severity.Critical, summary.Incident.Severity);
        Assert.Equal(AttackOutcome.LikelySucceeded, summary.Incident.Outcome);
    }

    [Fact]
    public async Task Different_sources_become_different_incidents()
    {
        await IngestAsync("p1", [.. Failures(0, 10, "203.0.113.1"), .. Failures(20, 10, "203.0.113.2")]);

        Assert.Equal(2, (await Incidents.ListAsync(10, Token)).Count);
    }

    [Fact]
    public async Task A_repeated_batch_changes_nothing()
    {
        var batch = Failures(0, 9);
        await IngestAsync("p1", batch);
        await IngestAsync("p1", batch);

        Assert.Empty(await Incidents.ListAsync(10, Token));
    }

    [Fact]
    public async Task Counting_continues_after_a_restart()
    {
        await IngestAsync("p1", Failures(0, 6));
        await RestartAsync();
        await IngestAsync("p2", Failures(6, 4));

        Assert.Single(await Incidents.ListAsync(10, Token));
        Assert.Equal("p2", await Ingestion.GetPositionAsync(s_source, Token));
    }

    [Fact]
    public async Task Counting_continues_when_the_server_was_down_for_a_day()
    {
        await IngestAsync("p1", Failures(0, 6));
        _time.Advance(TimeSpan.FromDays(1));
        await RestartAsync();
        await IngestAsync("p2", Failures(6, 4));

        Assert.Single(await Incidents.ListAsync(10, Token));
    }

    [Fact]
    public async Task An_ongoing_attack_is_not_reported_again_after_a_restart()
    {
        await IngestAsync("p1", Failures(0, 10));
        await RestartAsync();
        await IngestAsync("p2", Failures(10, 5));

        var incident = Assert.Single(await Incidents.ListAsync(10, Token)).Incident;
        var alert = Assert.Single((await Incidents.FindAsync(incident.Id, Token))!.Alerts);

        Assert.Equal(15, alert.EventCount);
        Assert.Equal(s_start.AddSeconds(14), incident.LastSeenAtUtc);
    }

    [Fact]
    public async Task A_login_from_a_new_place_is_reported_even_after_a_restart()
    {
        // The account's usual source is learned, and one login from it does not alarm.
        await IngestAsync("p1", [Event(0, EventTypes.AuthenticationSuccess, "203.0.113.7")]);
        Assert.Empty(await Incidents.ListAsync(10, Token));

        await RestartAsync();

        // After a restart the usual network is still familiar, but a different one is reported.
        await IngestAsync("p2", [Event(100, EventTypes.AuthenticationSuccess, "203.0.113.90")]);
        Assert.Empty(await Incidents.ListAsync(10, Token));

        await IngestAsync("p3", [Event(200, EventTypes.AuthenticationSuccess, "198.51.100.4")]);
        Assert.Equal(["AUTH-004"], Assert.Single(await Incidents.ListAsync(10, Token)).RuleIds);
    }

    [Fact]
    public async Task Incident_numbers_continue_after_a_restart()
    {
        await IngestAsync("p1", Failures(0, 10, "203.0.113.1"));
        await RestartAsync();
        await IngestAsync("p2", Failures(20, 10, "203.0.113.2"));

        Assert.Equal([2, 1], (await Incidents.ListAsync(10, Token)).Select(s => s.Incident.Id));
    }

    [Fact]
    public async Task A_failed_save_can_be_repeated_without_counting_twice()
    {
        var batch = Failures(0, 5);
        await using (var blocker = new SqliteConnection($"Data Source={Path.Combine(_directory, "secuvara.db")}"))
        {
            await blocker.OpenAsync(Token);
            await using var command = blocker.CreateCommand();
            command.CommandText =
                "CREATE TRIGGER fail BEFORE INSERT ON Events BEGIN SELECT RAISE(ABORT, 'disk full'); END";
            await command.ExecuteNonQueryAsync(Token);
            await Assert.ThrowsAnyAsync<Exception>(() => IngestAsync("p1", batch));
            command.CommandText = "DROP TRIGGER fail";
            await command.ExecuteNonQueryAsync(Token);
        }

        Assert.Null(await Ingestion.GetPositionAsync(s_source, Token));
        await IngestAsync("p1", batch);
        Assert.Empty(await Incidents.ListAsync(10, Token));
        await IngestAsync("p2", Failures(5, 5));
        Assert.Single(await Incidents.ListAsync(10, Token));
    }

    [Fact]
    public async Task Retention_keeps_recent_events_and_evidence()
    {
        await IngestAsync("p1", [.. Failures(0, 10), .. Failures(0, 3, "198.51.100.1")]);
        await IngestAsync("p2", Failures(5000, 2, "198.51.100.2"));

        var deleted = await _services.GetRequiredService<IRetentionStore>()
            .DeleteUnusedEventsAsync(s_start.AddSeconds(1000), Token);

        Assert.Equal(3, deleted);
        Assert.Equal(10, (await Incidents.FindAsync(1, Token))!.Evidence.Count);
    }

    [Fact]
    public async Task Deleting_the_oldest_events_frees_space_and_keeps_evidence()
    {
        var store = _services.GetRequiredService<IRetentionStore>();
        await IngestAsync("p1", Failures(0, 10));
        // Different addresses with one attempt each, which no rule minds.
        await IngestAsync("p2", [.. Enumerable.Range(0, 6000).Select(i =>
            Event(100 + i, EventTypes.AuthenticationFailure, $"10.1.{i / 250}.{i % 250}"))]);
        var before = await store.GetUsedBytesAsync(Token);

        Assert.Equal(5000, await store.DeleteOldestUnusedEventsAsync(s_start.AddDays(1), Token));

        Assert.InRange(await store.GetUsedBytesAsync(Token), 1, before / 2);
        Assert.Equal(10, (await Incidents.FindAsync(1, Token))!.Evidence.Count);
        Assert.Equal(1000, await store.DeleteOldestUnusedEventsAsync(s_start.AddDays(1), Token));
        Assert.Equal(0, await store.DeleteOldestUnusedEventsAsync(s_start.AddDays(1), Token));
    }

    private Task IngestAsync(string position, SecurityEvent[] events) =>
        Ingestion.IngestAsync(s_source, position, events, Token);

    private static SecurityEvent[] Failures(int firstSecond, int count, string ip = "203.0.113.7") =>
        [.. Enumerable.Range(firstSecond, count).Select(s => Event(s, EventTypes.AuthenticationFailure, ip))];

    private static SecurityEvent Event(int second, string type, string ip = "203.0.113.7") => new()
    {
        Id = Guid.NewGuid(),
        Type = type,
        OccurredAtUtc = s_start.AddSeconds(second),
        ObservedAtUtc = s_start.AddSeconds(second),
        Source = Source,
        SourceRef = $"{ip}-{second}-{type}",
        Host = "server-1",
        SourceIp = ip,
        User = "root",
    };

    private async Task RestartAsync()
    {
        await StopAsync();
        await StartAsync();
    }

    private async Task StartAsync()
    {
        _services = new ServiceCollection()
            .AddSingleton<TimeProvider>(_time)
            .AddSingleton<EventIngestion>()
            .AddSingleton<AlertQueue>()
            .AddSingleton<SelfTests>()
            .AddSingleton<KnownThreats>()
            .AddInfrastructure(_directory)
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider())
            .BuildServiceProvider();
        await _services.PrepareDatabaseAsync(Token);
    }

    private async Task StopAsync()
    {
        await _services.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }
}
