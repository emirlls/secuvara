using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Network;
using Secuvara.Domain.Network;

namespace Secuvara.Infrastructure.Storage;

internal sealed class NetworkStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : INetworkStore
{
    public async Task<IReadOnlyList<NetworkDevice>> GetDevicesAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.NetworkDevices.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<NetworkDevice>> GetDevicesAsync(long sensorId, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.NetworkDevices.AsNoTracking()
            .Where(d => d.SensorId == sensorId)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<GatewayApproval>> GetApprovalsAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.GatewayApprovals.AsNoTracking().OrderBy(a => a.ApprovedAtUtc).ToListAsync(cancellationToken);
    }

    public async Task SaveDevicesAsync(
        long sensorId, IReadOnlyCollection<NetworkDevice> devices, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.NetworkDevices.Where(d => d.SensorId == sensorId).ExecuteDeleteAsync(cancellationToken);
        context.NetworkDevices.AddRange(devices);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddApprovalAsync(
        GatewayApproval approval, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.GatewayApprovals.Add(approval);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveApprovalAsync(
        GatewayApproval approval, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.GatewayApprovals.Remove(approval);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
    }
}
