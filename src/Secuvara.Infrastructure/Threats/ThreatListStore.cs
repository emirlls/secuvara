using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Threats;
using Secuvara.Domain.Detection;
using Secuvara.Infrastructure.Storage;

namespace Secuvara.Infrastructure.Threats;

internal sealed class ThreatListStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : IThreatListStore
{
    public async Task<IReadOnlyList<ThreatList>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.ThreatLists.AsNoTracking().OrderBy(l => l.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, string>> LoadContentsAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.ThreatListContents.AsNoTracking().ToDictionaryAsync(c => c.Name, c => c.Text, cancellationToken);
    }

    public async Task SaveAsync(ThreatList list, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Also deletes the copy, which came from the old address.
        await context.ThreatLists.Where(l => l.Name == list.Name).ExecuteDeleteAsync(cancellationToken);
        context.ThreatLists.Add(list);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RemoveAsync(string name, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.ThreatLists.Where(l => l.Name == name).ExecuteDeleteAsync(cancellationToken);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveAttemptAsync(ThreatList list, string? content, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var saved = await context.ThreatLists.Where(l => l.Name == list.Name && l.Address == list.Address).ExecuteUpdateAsync(
            set => set
                .SetProperty(l => l.Entries, list.Entries)
                .SetProperty(l => l.UpdatedAtUtc, list.UpdatedAtUtc)
                .SetProperty(l => l.Attempts, list.Attempts)
                .SetProperty(l => l.NextAttemptAtUtc, list.NextAttemptAtUtc)
                .SetProperty(l => l.Failure, list.Failure)
                .SetProperty(l => l.FailureDetail, list.FailureDetail),
            cancellationToken);

        if (saved > 0 && content is not null)
        {
            await context.ThreatListContents.Where(c => c.Name == list.Name).ExecuteDeleteAsync(cancellationToken);
            context.ThreatListContents.Add(new ThreatListContent { Name = list.Name, Text = content });
            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
