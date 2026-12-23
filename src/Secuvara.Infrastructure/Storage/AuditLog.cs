using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;

namespace Secuvara.Infrastructure.Storage;

internal sealed class AuditLog(IDbContextFactory<SecuvaraDbContext> contextFactory) : IAuditLog
{
    public async Task WriteAsync(AuditEntry entry, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.AuditEntries.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditEntry>> ListAsync(
        long? beforeId, int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.AuditEntries.AsNoTracking()
            .Where(e => beforeId == null || e.Id < beforeId)
            .OrderByDescending(e => e.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }
}
