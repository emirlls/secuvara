using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Mail;
using Secuvara.Domain.Notifications;

namespace Secuvara.Infrastructure.Storage;

internal sealed class RecipientStore(IDbContextFactory<SecuvaraDbContext> contextFactory) : IRecipientStore
{
    public async Task<IReadOnlyList<Recipient>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Recipients.AsNoTracking().OrderBy(r => r.Address).ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(Recipient recipient, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var exists = await context.Recipients.AnyAsync(r => r.Address == recipient.Address, cancellationToken);

        context.Entry(recipient).State = exists ? EntityState.Modified : EntityState.Added;
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(string address, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Also deletes the notices.
        await context.Recipients.Where(r => r.Address == address).ExecuteDeleteAsync(cancellationToken);
        await context.Mails
            .Where(m => m.RecipientAddress == address && m.State == MailState.Waiting)
            .ExecuteDeleteAsync(cancellationToken);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
