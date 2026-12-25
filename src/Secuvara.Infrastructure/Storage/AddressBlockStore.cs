using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Blocking;
using Secuvara.Domain.Blocking;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;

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

    public async Task<bool> HasSignedInBeforeAttackAsync(
        string address, IReadOnlyCollection<string> ruleIds, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        var attackedAt = await context.Alerts
            .Where(a => a.SourceIp == address && ruleIds.Contains(a.RuleId))
            .Where(a => !context.Incidents.Any(i => i.Id == a.IncidentId && i.Status == IncidentStatus.FalsePositive))
            .MinAsync(a => (DateTimeOffset?)a.FirstEventAtUtc, cancellationToken);

        return await context.Events.AnyAsync(
            e => e.SourceIp == address
                && e.Type == EventTypes.AuthenticationSuccess
                && (attackedAt == null || e.OccurredAtUtc < attackedAt),
            cancellationToken);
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
