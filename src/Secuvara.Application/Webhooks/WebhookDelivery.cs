using Secuvara.Application.Incidents;
using Secuvara.Application.Settings;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Webhooks;

/// <summary>Tells webhooks what they have not heard about yet. Must not run twice at the same time.</summary>
public sealed class WebhookDelivery(
    IWebhookStore store,
    IIncidentReader incidents,
    ISettingsStore settings,
    IWebhookTransport transport,
    WebhookWriter writer,
    TimeProvider timeProvider)
{
    // Old news would only bury what happens now. The panel still has all of it.
    private static readonly TimeSpan s_lifetime = TimeSpan.FromDays(2);
    private static readonly TimeSpan s_hour = TimeSpan.FromHours(1);

    // Only a limit against floods, so it may start over with the server.
    private readonly Dictionary<string, List<DateTimeOffset>> _sent = [];

    public async Task SendDueAsync(CancellationToken cancellationToken)
    {
        var waiting = await store.ListNoticesAsync(cancellationToken);

        if (waiting.Count == 0)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var isExpired = waiting.ToLookup(notice => notice.CreatedAtUtc < now - s_lifetime);

        if (isExpired[true].Any())
        {
            await store.RemoveNoticesAsync([.. isExpired[true].Select(notice => notice.Id)], cancellationToken);
        }

        var notices = isExpired[false].ToLookup(notice => notice.WebhookName);
        var limit = (await settings.GetAsync(cancellationToken)).Values.MailHourlyLimit;

        foreach (var webhook in await store.ListAsync(cancellationToken))
        {
            if (webhook.NextAttemptAtUtc <= now && notices.Contains(webhook.Name))
            {
                await SendAsync(webhook, [.. notices[webhook.Name]], limit, cancellationToken);
            }
        }
    }

    private async Task SendAsync(
        Webhook webhook, IReadOnlyList<PendingWebhookNotice> notices, int limit, CancellationToken cancellationToken)
    {
        var sent = GetSent(webhook.Name);
        var found = await incidents.GetAsync(
            [.. notices.Select(notice => notice.IncidentId).Distinct()], cancellationToken);
        var (alone, combined) = HourlyLimit.Divide(found.Count, sent.Count, limit);

        if (alone + combined == 0)
        {
            return;
        }

        if (await store.FindAddressAsync(webhook.Name, cancellationToken) is not { } address)
        {
            await store.SaveAttemptAsync(
                webhook.Failed(WebhookFailureCode.AddressMissing, detail: null, timeProvider.GetUtcNow()), cancellationToken);
            return;
        }

        // The most serious ones are sent first.
        var ordered = found.OrderByDescending(summary => summary.Incident.Severity)
            .ThenBy(summary => summary.Incident.Id)
            .ToList();
        List<IReadOnlyList<IncidentSummary>> messages = [.. ordered.Take(alone).Select(summary => new[] { summary })];

        if (combined > 0)
        {
            messages.Add(ordered[alone..]);
        }

        foreach (var message in messages)
        {
            var failure = await transport.SendAsync(address, writer.Write(webhook, message), cancellationToken);
            var now = timeProvider.GetUtcNow();

            if (failure is not null)
            {
                await store.SaveAttemptAsync(webhook.Failed(failure.Code, failure.Detail, now), cancellationToken);
                return;
            }

            sent.Add(now);
            var ids = message.Select(summary => summary.Incident.Id).ToHashSet();
            await store.RemoveNoticesAsync(
                [.. notices.Where(notice => ids.Contains(notice.IncidentId)).Select(notice => notice.Id)], cancellationToken);
            webhook = webhook.Sent(now);
            await store.SaveAttemptAsync(webhook, cancellationToken);
        }
    }

    private List<DateTimeOffset> GetSent(string name)
    {
        if (!_sent.TryGetValue(name, out var times))
        {
            _sent[name] = times = [];
        }

        times.RemoveAll(time => time <= timeProvider.GetUtcNow() - s_hour);
        return times;
    }
}
