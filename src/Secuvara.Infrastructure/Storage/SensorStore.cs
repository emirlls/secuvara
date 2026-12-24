using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Sensors;

namespace Secuvara.Infrastructure.Storage;

internal sealed class SensorStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : ISensorStore
{
    public async Task<IReadOnlyList<JoinedSensor>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Sensors.AsNoTracking().ToListAsync(cancellationToken);
    }

    public async Task<JoinedSensor> AddAsync(
        JoinedSensor sensor, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        context.Sensors.Add(sensor);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        return sensor;
    }

    public async Task RemoveAsync(long id, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.Sensors.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
        await context.Positions.Where(p => p.SensorId == id).ExecuteDeleteAsync(cancellationToken);

        // Approvals stay, because other sensors may be in the same network.
        await context.NetworkDevices.Where(d => d.SensorId == id).ExecuteDeleteAsync(cancellationToken);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
