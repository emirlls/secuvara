using System.Globalization;
using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;
using Secuvara.Sensor.Windows;

namespace Secuvara.IntegrationTests.Windows;

/// <summary>Reads the real System log, which every Windows has and every user may read.</summary>
[SupportedOSPlatform("windows")]
public sealed class EventLogSourceTests
{
    private const string Informational = "*[System[Level=4]]";

    public static bool IsWindows => OperatingSystem.IsWindows();

    public static bool IsOrdinaryUser => OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public async Task A_new_source_starts_at_the_end()
    {
        var first = (await ReadAsync(position: null, count: 1))[0];

        Assert.Empty(first.Events);
        Assert.True(long.Parse(first.Position, CultureInfo.InvariantCulture) > 0);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public async Task Continues_after_its_position_without_gaps_or_repetition()
    {
        var expected = (await ReadAsync("0", count: 2)).SelectMany(batch => batch.Events).ToList();
        var middle = expected[expected.Count / 2];

        var continued = (await ReadAsync(middle.SourceRef, count: 2)).SelectMany(batch => batch.Events).ToList();

        var remaining = expected.SkipWhile(e => e != middle).Skip(1).Select(e => e.SourceRef).ToList();

        Assert.NotEmpty(remaining);
        Assert.Equal(remaining, continued.Take(remaining.Count).Select(e => e.SourceRef));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public async Task Starts_over_when_the_record_numbers_did()
    {
        var fromStart = await ReadAsync("0", count: 2);
        var afterReset = await ReadAsync(long.MaxValue.ToString(CultureInfo.InvariantCulture), count: 2);

        Assert.Equal(fromStart[1].Events[0].SourceRef, afterReset[1].Events[0].SourceRef);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public async Task A_record_that_cannot_be_understood_is_skipped()
    {
        var calls = 0;
        var batches = await ReadAsync(
            "0", count: 2, xml => ++calls == 1 ? throw new FormatException() : Collect(xml));

        Assert.NotEmpty(batches[1].Events);
        Assert.Equal(calls - 1, batches[1].Events.Count);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    public async Task A_missing_log_is_reported() =>
        Assert.Equal(SourceState.NotFound, (await ReadFailingAsync("Secuvara-Does-Not-Exist")).State);

    [Fact(SkipUnless = nameof(IsOrdinaryUser), Skip = "Only for users without administrator rights")]
    public async Task Missing_rights_are_reported() =>
        Assert.Equal(SourceState.PermissionDenied, (await ReadFailingAsync("Security")).State);

    private static async Task<LogSourceException> ReadFailingAsync(string log) =>
        await Assert.ThrowsAsync<LogSourceException>(async () =>
            await Create(log, Collect).ReadAsync(null, Token).FirstAsync(Token));

    private static async Task<List<LogBatch>> ReadAsync(
        string? position, int count, Func<string, CollectedEvent?>? parse = null) =>
        await Create("System", parse ?? Collect).ReadAsync(position, Token).Take(count).ToListAsync(Token);

    private static EventLogSource Create(string log, Func<string, CollectedEvent?> parse) =>
        new("eventlog/test", log, Informational, parse, NullLogger<EventLogSource>.Instance);

    private static CollectedEvent Collect(string xml)
    {
        var id = XDocument.Parse(xml).Descendants().First(e => e.Name.LocalName == "EventRecordID").Value;
        return new CollectedEvent("test", DateTimeOffset.UnixEpoch, id, null, null, string.Empty);
    }
}
