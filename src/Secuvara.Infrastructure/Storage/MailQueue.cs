using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Mail;

namespace Secuvara.Infrastructure.Storage;

internal sealed class MailQueue(IDbContextFactory<SecuvaraDbContext> contextFactory) : IMailQueue
{
    private const int MaxDue = 100;

    public async Task<IReadOnlyList<PendingNotice>> ListNoticesAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.PendingNotices.AsNoTracking().OrderBy(n => n.Id).ToListAsync(cancellationToken);
    }

    public async Task<int> CountNoticeMailsAsync(
        string address, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Mails.CountAsync(
            m => m.RecipientAddress == address && m.Kind == MailKind.Notice && m.CreatedAtUtc > since, cancellationToken);
    }

    public async Task AddNoticeMailsAsync(
        string address,
        IReadOnlyCollection<PendingNotice> handled,
        IReadOnlyCollection<OutgoingMail> mails,
        CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var ids = handled.Select(notice => notice.Id).ToList();

        // Removing a recipient removes their notices, so nothing is left to do then.
        if (await context.PendingNotices.Where(n => ids.Contains(n.Id)).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return;
        }

        context.Mails.AddRange(mails);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddDigestAsync(OutgoingMail mail, DateTimeOffset until, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var updated = await context.Recipients
            .Where(r => r.Address == mail.RecipientAddress)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.DigestedUntilUtc, until), cancellationToken);

        if (updated == 0)
        {
            return;
        }

        context.Mails.Add(mail);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OutgoingMail>> ListDueAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Mails.AsNoTracking()
            .Where(m => m.State == MailState.Waiting && m.NextAttemptAtUtc <= now)
            .OrderBy(m => m.CreatedAtUtc)
            .Take(MaxDue)
            .ToListAsync(cancellationToken);
    }

    public async Task SaveAttemptAsync(OutgoingMail mail, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        // Does nothing when the recipient, and with them the mail, was removed while it was sent.
        await context.Mails.Where(m => m.Id == mail.Id).ExecuteUpdateAsync(
            set => set
                .SetProperty(m => m.State, mail.State)
                .SetProperty(m => m.Attempts, mail.Attempts)
                .SetProperty(m => m.NextAttemptAtUtc, mail.NextAttemptAtUtc)
                .SetProperty(m => m.SentAtUtc, mail.SentAtUtc)
                .SetProperty(m => m.Failure, mail.Failure)
                .SetProperty(m => m.FailureDetail, mail.FailureDetail)
                .SetProperty(m => m.Html, mail.Html)
                .SetProperty(m => m.Text, mail.Text),
            cancellationToken);
    }

    public async Task ResumeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var codes = MailFailure.ServerCodes.Cast<MailFailureCode?>().ToList();

        await context.Mails
            .Where(m => m.State == MailState.Waiting && codes.Contains(m.Failure))
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.NextAttemptAtUtc, now), cancellationToken);
    }

    public async Task<bool> RetryAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Mails
            .Where(m => m.Id == id && m.State != MailState.Sent)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(m => m.State, MailState.Waiting)
                    .SetProperty(m => m.Attempts, 0)
                    .SetProperty(m => m.NextAttemptAtUtc, now),
                cancellationToken) > 0;
    }

    public async Task<IReadOnlyList<MailSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await context.Mails
            .OrderByDescending(m => m.CreatedAtUtc)
            .ThenByDescending(m => m.Id)
            .Take(limit)
            .Select(m => new MailSummary(
                m.Id,
                m.RecipientAddress,
                m.Kind,
                m.Subject,
                m.State,
                m.Attempts,
                m.CreatedAtUtc,
                m.NextAttemptAtUtc,
                m.SentAtUtc,
                m.Failure,
                m.FailureDetail))
            .ToListAsync(cancellationToken);
    }

    public async Task<MailCounts> CountAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        return new MailCounts(
            await context.Mails.CountAsync(m => m.State == MailState.Waiting, cancellationToken),
            await context.Mails.CountAsync(m => m.State == MailState.Waiting && m.Failure != null, cancellationToken),
            await context.Mails.CountAsync(m => m.State == MailState.Failed, cancellationToken));
    }
}
