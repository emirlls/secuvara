using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Blocking;
using Secuvara.Domain.Blocking;

namespace Secuvara.Infrastructure.Storage;

internal sealed class AddressBlockStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : IAddressBlockStore
{
    public async Task<IReadOnlyList<AddressBlock>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.AddressBlocks.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(AddressBlock block, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.AddressBlocks
            .Where(b => b.Address == block.Address || b.ExpiresAtUtc <= block.CreatedAtUtc)
            .ExecuteDeleteAsync(cancellationToken);
        context.AddressBlocks.Add(block);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RemoveAsync(string address, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.AddressBlocks.Where(b => b.Address == address).ExecuteDeleteAsync(cancellationToken);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
