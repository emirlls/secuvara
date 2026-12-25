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

        if (!await incident.AnyAsync(cancellationToken))
        {
            return false;
        }

        // Only what was decided is written, because detection may be updating the rest.
        if (activity.Status is { } status)
        {
            await incident.ExecuteUpdateAsync(set => set.SetProperty(i => i.Status, status), cancellationToken);
        }

        if (activity.Assignee is { } name)
        {
            var assignee = name.Length == 0 ? null : name;
            await incident.ExecuteUpdateAsync(set => set.SetProperty(i => i.Assignee, assignee), cancellationToken);
        }

        context.IncidentActivities.Add(activity);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
