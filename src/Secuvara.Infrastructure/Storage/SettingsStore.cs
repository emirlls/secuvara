using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;

namespace Secuvara.Infrastructure.Storage;

internal sealed class SettingsStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : ISettingsStore
{
    public async Task<VersionedSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Settings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is { } row
            ? new VersionedSettings(JsonSerializer.Deserialize<PanelSettings>(row.Values)!, row.Version)
            : new VersionedSettings(new PanelSettings(), Version: 0);
    }

    public async Task<bool> TrySaveAsync(
        PanelSettings settings,
        int expectedVersion,
        IReadOnlyCollection<AuditEntry> audit,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var values = JsonSerializer.Serialize(settings);
        var version = expectedVersion + 1;

        var saved = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "Settings" ("Id", "Version", "Values") VALUES ({SettingsRow.SingleId}, {version}, {values})
            ON CONFLICT ("Id") DO UPDATE SET "Version" = {version}, "Values" = {values}
            WHERE "Version" = {expectedVersion}
            """,
            cancellationToken);

        if (saved == 0)
        {
            return false;
        }

        context.AuditEntries.AddRange(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}

/// <summary>The only row of its table.</summary>
internal sealed class SettingsRow
{
    public const int SingleId = 1;

    public int Id { get; init; }

    public int Version { get; init; }

    public required string Values { get; init; }
}
