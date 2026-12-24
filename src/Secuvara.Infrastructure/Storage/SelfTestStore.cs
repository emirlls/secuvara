using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Testing;
using Secuvara.Domain.Testing;

namespace Secuvara.Infrastructure.Storage;

internal sealed class SelfTestStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : ISelfTestStore
{
    /// <summary>Only the last test matters. The audit log says when there were others.</summary>
    public async Task AddAsync(SelfTest test, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        context.SelfTests.Add(test);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await context.SelfTests.Where(t => t.Id != test.Id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateAsync(SelfTest test, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.SelfTests.Update(test);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<SelfTest?> FindLatestAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.SelfTests.AsNoTracking().OrderByDescending(t => t.Id).FirstOrDefaultAsync(cancellationToken);
    }
}
