using Secuvara.Application.Incidents;
using Secuvara.Application.Settings;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Mail;

/// <summary>Turns incidents and passing time into mails in the queue. Sends nothing itself.</summary>
public sealed class Notifications(
    IMailQueue queue,
    IRecipientStore recipients,
    IIncidentReader incidents,
    ISettingsStore settings,
    MailWriter writer,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan s_hour = TimeSpan.FromHours(1);

    public async Task QueueAsync(CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;
        var notices = (await queue.ListNoticesAsync(cancellationToken)).ToLookup(notice => notice.RecipientAddress);

        foreach (var recipient in await recipients.ListAsync(cancellationToken))
        {
            await QueueNoticesAsync(
                recipient, [.. notices[recipient.Address]], values.MailHourlyLimit, cancellationToken);
            await QueueDigestAsync(recipient, values.MailDigestHour, cancellationToken);
        }
    }

    private async Task QueueNoticesAsync(
        Recipient recipient, IReadOnlyList<PendingNotice> notices, int limit, CancellationToken cancellationToken)
    {
        if (notices.Count == 0)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var sent = await queue.CountNoticeMailsAsync(recipient.Address, now - s_hour, cancellationToken);
        var found = await incidents.GetAsync(
            [.. notices.Select(notice => notice.IncidentId).Distinct()], cancellationToken);
        var (alone, combined) = HourlyLimit.Divide(found.Count, sent, limit);

        if (alone + combined == 0)
        {
            return;
        }

        var ordered = found.OrderByDescending(summary => summary.Incident.Severity)
            .ThenBy(summary => summary.Incident.Id)
            .ToList();
        var contents = ordered.Take(alone).Select(summary => writer.WriteNotice(recipient, summary)).ToList();

        if (combined > 0)
        {
            contents.Add(writer.WriteCombined(recipient, ordered[alone..]));
        }

        await queue.AddNoticeMailsAsync(
            recipient.Address,
            notices,

            // The most serious ones are sent first.
            [.. contents.Select((content, i) => ToMail(recipient, MailKind.Notice, content, now.AddTicks(i - contents.Count)))],
            cancellationToken);
    }

    private async Task QueueDigestAsync(Recipient recipient, int hour, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var period = DigestSchedule.FindDue(
            recipient.Digest, hour, recipient.DigestedUntilUtc, now, timeProvider.LocalTimeZone);

        if (period is null)
        {
            return;
        }

        var content = await writer.WriteDigestAsync(recipient, period, cancellationToken);
        await queue.AddDigestAsync(ToMail(recipient, MailKind.Digest, content, now), period.To, cancellationToken);
    }

    private static OutgoingMail ToMail(Recipient recipient, MailKind kind, MailContent content, DateTimeOffset now) =>
        OutgoingMail.Create(recipient.Address, recipient.Name, kind, content, now);
}
