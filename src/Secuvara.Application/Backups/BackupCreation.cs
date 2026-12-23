using Secuvara.Application.Access;
using Secuvara.Application.Audit;

namespace Secuvara.Application.Backups;

public sealed class BackupCreation(IBackupStore store, IAuditLog audit, TimeProvider timeProvider)
{
    /// <summary>The caller must close the stream.</summary>
    public async Task<Stream> CreateAsync(Actor actor, CancellationToken cancellationToken)
    {
        // Written first, so that the backup itself says where it comes from.
        await audit.WriteAsync(
            AuditEntry.Create(timeProvider.GetUtcNow(), actor, AuditActions.BackupCreated), cancellationToken);

        return await store.CreateAsync(cancellationToken);
    }
}
