using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Notifications;
using Secuvara.Infrastructure.Storage;

namespace Secuvara.Infrastructure.Webhooks;

/// <summary>
/// Encrypts the addresses with keys that are kept outside the database, because whoever knows an
/// address can write to the channel.
/// </summary>
internal sealed class WebhookStore(
    IDbContextFactory<SecuvaraDbContext> contextFactory, IDataProtectionProvider protection) : IWebhookStore
{
    private readonly IDataProtector _protector = protection.CreateProtector("Secuvara.WebhookAddress");

    public async Task<IReadOnlyList<Webhook>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Webhooks.AsNoTracking().OrderBy(w => w.Name).ToListAsync(cancellationToken);
    }

    public async Task<Uri?> FindAddressAsync(string name, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (await context.Secrets.FindAsync([ToSecretName(name)], cancellationToken) is not { } secret)
        {
            return null;
        }

        try
        {
            return new Uri(_protector.Unprotect(secret.Value));
        }
        catch (CryptographicException)
        {
            // The database comes from another machine. Somebody has to enter the address again.
            return null;
        }
    }

    public async Task SaveAsync(Webhook webhook, Uri? address, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var exists = await context.Webhooks.AnyAsync(w => w.Name == webhook.Name, cancellationToken);
        context.Entry(webhook).State = exists ? EntityState.Modified : EntityState.Added;

        if (address is not null)
        {
            var name = ToSecretName(webhook.Name);
            var value = _protector.Protect(address.AbsoluteUri);

            if (await context.Secrets.FindAsync([name], cancellationToken) is { } secret)
            {
                secret.Value = value;
            }
            else
            {
                context.Secrets.Add(new ProtectedSecret { Name = name, Value = value });
            }
        }

        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(string name, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var secretName = ToSecretName(name);

        // Also deletes the notices.
        await context.Webhooks.Where(w => w.Name == name).ExecuteDeleteAsync(cancellationToken);
        await context.Secrets.Where(s => s.Name == secretName).ExecuteDeleteAsync(cancellationToken);
        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveAttemptAsync(Webhook webhook, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Only what the attempt changed, because somebody may have edited the rest.
        await context.Webhooks.Where(w => w.Name == webhook.Name).ExecuteUpdateAsync(
            set => set
                .SetProperty(w => w.Attempts, webhook.Attempts)
                .SetProperty(w => w.NextAttemptAtUtc, webhook.NextAttemptAtUtc)
                .SetProperty(w => w.LastSentAtUtc, webhook.LastSentAtUtc)
                .SetProperty(w => w.Failure, webhook.Failure)
                .SetProperty(w => w.FailureDetail, webhook.FailureDetail),
            cancellationToken);
    }

    public async Task<IReadOnlyList<PendingWebhookNotice>> ListNoticesAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.PendingWebhookNotices.AsNoTracking().OrderBy(n => n.Id).ToListAsync(cancellationToken);
    }

    public async Task RemoveNoticesAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await context.PendingWebhookNotices.Where(n => ids.Contains(n.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    private static string ToSecretName(string name) => $"webhook:{name}";
}
