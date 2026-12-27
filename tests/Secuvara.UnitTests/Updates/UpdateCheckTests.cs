using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;
using Secuvara.Application.Updates;
using Secuvara.Domain.Sensors;

namespace Secuvara.UnitTests.Updates;

public sealed class UpdateCheckTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 27, 0, 0, 0, TimeSpan.Zero));
    private readonly Source _source = new();
    private readonly Store _settings = new();
    private readonly UpdateCheck _updates;

    public UpdateCheckTests() => _updates = new UpdateCheck(Version("0.10.0"), _source, _settings, _time);

    [Fact]
    public async Task Nobody_is_asked_unless_an_administrator_wants_it()
    {
        _settings.Values = new PanelSettings();

        await RunAsync();

        Assert.Equal((0, null), (_source.Questions, _updates.Newer));
    }

    [Fact]
    public async Task A_newer_version_is_known_until_it_is_turned_off()
    {
        await RunAsync();
        Assert.Equal("0.11.0", _updates.Newer?.ToString());

        _settings.Values = new PanelSettings();
        await RunAsync();
        Assert.Null(_updates.Newer);
    }

    [Fact]
    public async Task The_version_that_runs_is_not_news()
    {
        _source.Latest = "0.10.0";

        await RunAsync();

        Assert.Equal((1, null), (_source.Questions, _updates.Newer));
    }

    [Fact]
    public async Task It_asks_once_a_day_and_sooner_when_nobody_answered()
    {
        await RunAsync();
        _time.Advance(TimeSpan.FromHours(23));
        await RunAsync();
        Assert.Equal(1, _source.Questions);

        _source.Latest = null;
        _time.Advance(TimeSpan.FromHours(1));
        await RunAsync();
        _time.Advance(TimeSpan.FromHours(1));
        await RunAsync();

        Assert.Equal((3, true), (_source.Questions, _updates.HasFailed));
        // What was true before still is.
        Assert.Equal("0.11.0", _updates.Newer?.ToString());
    }

    private Task RunAsync() => _updates.RunDueAsync(TestContext.Current.CancellationToken);

    private static SoftwareVersion Version(string value) =>
        SoftwareVersion.TryParse(value, out var version) ? version : throw new ArgumentException(value);

    private sealed class Source : IReleaseSource
    {
        public string? Latest { get; set; } = "0.11.0";

        public int Questions { get; private set; }

        public Task<SoftwareVersion?> FindLatestAsync(CancellationToken cancellationToken)
        {
            Questions++;
            return Task.FromResult(Latest is null ? null : Version(Latest));
        }
    }

    private sealed class Store : ISettingsStore
    {
        public PanelSettings Values { get; set; } = new() { ChecksForUpdates = true };

        public Task<VersionedSettings> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new VersionedSettings(Values, 1));

        public Task<bool> TrySaveAsync(
            PanelSettings settings,
            int expectedVersion,
            IReadOnlyCollection<AuditEntry> audit,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
