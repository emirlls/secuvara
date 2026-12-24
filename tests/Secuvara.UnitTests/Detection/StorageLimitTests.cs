using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Application.Settings;

namespace Secuvara.UnitTests.Detection;

public sealed class StorageLimitTests
{
    private const long Gigabyte = 1024L * 1024 * 1024;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nothing_is_deleted_while_there_is_space()
    {
        var store = new FakeStore(usedBytes: 4 * Gigabyte, unusedBytes: 4 * Gigabyte);

        Assert.Null(await Create(store).ApplyAsync(Token));
        Assert.Equal(4 * Gigabyte, store.UsedBytes);
    }

    [Fact]
    public async Task Close_to_the_limit_it_deletes_until_there_is_space_again()
    {
        var store = new FakeStore(usedBytes: 46 * Gigabyte / 10, unusedBytes: 4 * Gigabyte);

        var use = await Create(store).ApplyAsync(Token);

        Assert.Equal(new StorageUse(46 * Gigabyte / 10, 5 * Gigabyte), use);
        Assert.InRange(store.UsedBytes, 39 * Gigabyte / 10, 4 * Gigabyte);
    }

    [Fact]
    public async Task It_warns_and_stops_when_only_incidents_are_left()
    {
        var store = new FakeStore(usedBytes: 6 * Gigabyte, unusedBytes: Gigabyte / 2);

        Assert.NotNull(await Create(store).ApplyAsync(Token));
        Assert.Equal(55 * Gigabyte / 10, store.UsedBytes);
    }

    private static StorageLimit Create(FakeStore store) => new(store, new DefaultSettings(), new FakeTimeProvider());

    private sealed class DefaultSettings : ISettingsStore
    {
        public Task<VersionedSettings> GetAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new VersionedSettings(new PanelSettings(), Version: 0));

        public Task<bool> TrySaveAsync(
            PanelSettings settings,
            int expectedVersion,
            IReadOnlyCollection<AuditEntry> audit,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeStore(long usedBytes, long unusedBytes) : IRetentionStore
    {
        private long _unusedBytes = unusedBytes;

        public long UsedBytes { get; private set; } = usedBytes;

        public Task<int> DeleteOldestUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken)
        {
            var deleted = Math.Min(_unusedBytes, Gigabyte / 20);
            _unusedBytes -= deleted;
            UsedBytes -= deleted;
            return Task.FromResult(deleted > 0 ? 1 : 0);
        }

        public Task<long> GetUsedBytesAsync(CancellationToken cancellationToken) => Task.FromResult(UsedBytes);

        public Task<int> DeleteUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> DeleteIncidentsAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> DeleteMailsAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<int> DeleteAuditEntriesAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
