using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Incidents;
using Secuvara.Domain.Incidents;

namespace Secuvara.Infrastructure.Storage;

internal sealed class IncidentActivityStore(IDbContextFactory<SecuvaraDbContext> contextFactory)
    : IIncidentActivityStore
{
    public async Task<bool> TryAddAsync(IncidentActivity activity, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var incident = context.Incidents.Where(i => i.Id == activity.IncidentId);

        // Only the status is written, because detection may be updating the rest.
        var exists = activity.Status is { } status
            ? await incident.ExecuteUpdateAsync(set => set.SetProperty(i => i.Status, status), cancellationToken) > 0
            : await incident.AnyAsync(cancellationToken);

        if (!exists)
        {
            return false;
        }

        context.IncidentActivities.Add(activity);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
