using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.UnitTests.Parsing;

/// <summary>Reports programs added to a registry autorun key.</summary>
public sealed class RegistryAutorunSourceTests
{
    private const string Run = @"HKLM\Software\Microsoft\Windows\CurrentVersion\Run";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly List<AutorunEntry> _entries = [];

    [Fact]
    public async Task Entries_that_appear_after_the_start_are_reported()
    {
        _entries.Add(new(Run, "OneDrive", @"C:\Program Files\OneDrive.exe", null));
        await using var reader = await OpenAsync();

        _entries.Add(new(@"HKU\S-1-5-21-7\Software\Microsoft\Windows\CurrentVersion\Run", "Evil", "cmd.exe /c echo sim", @"EMIR\user"));

        var added = Assert.Single(await reader.ReadAsync());
        Assert.Equal(CollectedEventTypes.AutorunAdded, added.Type);
        Assert.Equal("Evil", added.Target);
        Assert.Equal(@"EMIR\user", added.User);
        Assert.Contains("cmd.exe /c echo sim", added.Excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entries_already_there_at_the_start_are_not_reported()
    {
        _entries.Add(new(Run, "OneDrive", @"C:\x.exe", null));
        await using var reader = await OpenAsync();

        _entries.Add(new(Run, "Evil", "x", null));

        var added = Assert.Single(await reader.ReadAsync());
        Assert.Equal("Evil", added.Target);
    }

    [Fact]
    public async Task A_known_entry_is_not_reported_again_after_a_restart()
    {
        _entries.Add(new(Run, "OneDrive", @"C:\x.exe", null));
        string position;
        await using (var reader = await OpenAsync())
        {
            _entries.Add(new(Run, "Evil", "x", null));
            await reader.ReadAsync();
            position = reader.Position;
        }

        await using var restarted = await OpenAsync(position);
        _entries.Add(new(Run, "Evil2", "x", null));

        var added = Assert.Single(await restarted.ReadAsync());
        Assert.Equal("Evil2", added.Target);
    }

    // Whoever changes the command of an existing subscription does not need a new one.
    [Fact]
    public async Task A_changed_command_is_reported_where_that_matters()
    {
        _entries.AddRange([new(Run, "OneDrive", "old", null), Consumer("Backup\nTool", "backup.exe")]);
        await using var reader = await OpenAsync();
        _entries.Clear();
        _entries.AddRange([new(Run, "OneDrive", "new", null), Consumer("Backup\nTool", "other.exe")]);

        var changed = Assert.Single(await reader.ReadAsync());

        Assert.Equal("host.wmi-consumer-added", changed.Type);
        Assert.Contains("other.exe", changed.Excerpt, StringComparison.Ordinal);

        // The line break in the name must not split the position.
        await using var restarted = await OpenAsync(reader.Position);
        _entries.Add(Consumer("Third", "x"));
        Assert.Equal("Third", Assert.Single(await restarted.ReadAsync()).Target);
    }

    private static AutorunEntry Consumer(string name, string command) =>
        new(@"root\subscription\CommandLineEventConsumer", name, command, null)
        {
            Type = CollectedEventTypes.WmiConsumerAdded,
            ReportsChanges = true,
        };

    private Task<Reader> OpenAsync(string? position = null) =>
        Reader.OpenAsync(
            new RegistryAutorunSource("autorun/registry", () => _entries.ToList(), TimeProvider.System)
            {
                Interval = TimeSpan.FromMilliseconds(20),
            },
            position);

    private sealed class Reader(IAsyncEnumerator<LogBatch> batches, string position) : IAsyncDisposable
    {
        public string Position { get; private set; } = position;

        public static async Task<Reader> OpenAsync(RegistryAutorunSource source, string? position)
        {
            var batches = source.ReadAsync(position, Token).GetAsyncEnumerator(Token);
            Assert.True(await batches.MoveNextAsync());
            Assert.Empty(batches.Current.Events);
            return new Reader(batches, batches.Current.Position);
        }

        public async Task<IReadOnlyList<CollectedEvent>> ReadAsync()
        {
            do
            {
                Assert.True(await batches.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), Token));
            }
            while (batches.Current.Events.Count == 0);

            Position = batches.Current.Position;
            return batches.Current.Events;
        }

        public ValueTask DisposeAsync() => batches.DisposeAsync();
    }
}
