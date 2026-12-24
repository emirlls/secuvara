using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Secuvara.Infrastructure.Storage;

namespace Secuvara.IntegrationTests.Backups;

public sealed class UpgradeTests : IDisposable
{
    private readonly TestEndpoint _test = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Database => Path.Combine(_test.DataDirectory, "secuvara.db");

    private string Backups => Path.Combine(_test.DataDirectory, "backups");

    public void Dispose() => _test.Dispose();

    [Fact]
    public async Task An_older_database_is_copied_and_then_upgraded()
    {
        await CreateDatabaseAsync(migration: "Network");

        await using (await RunningServer.StartAsync(_test))
        {
        }

        var copy = Assert.Single(Directory.GetFiles(Backups, "*-before-upgrade.db"));
        Assert.Equal(3, (await GetMigrationsAsync(copy)).Count);
        await using var context = Open(Database);
        Assert.Empty(await context.Database.GetPendingMigrationsAsync(Token));
        Assert.Equal("kept", (await context.AuditEntries.SingleAsync(Token)).Action);
    }

    [Fact]
    public async Task Alerts_of_an_older_version_still_belong_together()
    {
        await CreateDatabaseAsync(migration: "Mail");
        await using (var old = Open(Database))
        {
            await old.Database.ExecuteSqlAsync($"""
                INSERT INTO Incidents (Id, Status, GroupKey, SourceIp, Host, Severity, Stage, Outcome, FirstSeenAtUtc, LastSeenAtUtc)
                VALUES (7, 0, 'ip:203.0.113.7', '203.0.113.7', 'server-1', 2, 2, 1, 1, 1),
                       (8, 1, 'ip:203.0.113.8', '203.0.113.8', 'server-1', 2, 3, 2, 1, 1)
                """, Token);
        }

        await using (await RunningServer.StartAsync(_test))
        {
        }

        await using var context = Open(Database);
        var incidents = await context.Incidents.OrderBy(incident => incident.Id).ToListAsync(Token);
        Assert.Equal(["ip:203.0.113.7"], incidents[0].Links);
        Assert.All(incidents, incident => Assert.Equal(["server-1"], incident.Hosts));

        // Only the second attacker got in.
        Assert.Empty(incidents[0].ReachedHosts);
        Assert.Equal(["server-1"], incidents[1].ReachedHosts);
    }

    [Fact]
    public async Task A_current_database_is_not_copied()
    {
        await using (await RunningServer.StartAsync(_test))
        {
        }

        await using (await RunningServer.StartAsync(_test))
        {
        }

        Assert.False(Directory.Exists(Backups));
    }

    [Fact]
    public async Task Only_the_newest_copies_are_kept()
    {
        Directory.CreateDirectory(Backups);

        for (var i = 1; i <= 7; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(Backups, $"2020010{i}-000000000-before-upgrade.db"), "", Token);
        }

        await CreateDatabaseAsync(migration: "Network");

        await using (await RunningServer.StartAsync(_test))
        {
        }

        var names = Directory.GetFiles(Backups).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(5, names.Count);
        Assert.StartsWith("20200104", names[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_database_from_a_newer_version_is_left_alone()
    {
        await CreateDatabaseAsync(migration: "Mail");
        await using (var context = Open(Database))
        {
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO __EFMigrationsHistory VALUES ('99990101000000_Future', '99.0.0')", Token);
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunningServer.StartAsync(_test));
    }

    private async Task CreateDatabaseAsync(string migration)
    {
        Directory.CreateDirectory(_test.DataDirectory);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                _test.DataDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        await using var context = Open(Database);
        await context.Database.MigrateAsync(migration, Token);
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO AuditEntries (AtUtc, Actor, Action) VALUES (1, 'cli:test', 'kept')", Token);
    }

    private static async Task<List<string>> GetMigrationsAsync(string path)
    {
        await using var context = Open(path);
        return [.. await context.Database.GetAppliedMigrationsAsync(Token)];
    }

    private static SecuvaraDbContext Open(string path) =>
        new(new DbContextOptionsBuilder<SecuvaraDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options);
}
