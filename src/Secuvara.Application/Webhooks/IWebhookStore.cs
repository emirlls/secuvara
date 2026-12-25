using Secuvara.Application.Audit;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Webhooks;

/// <summary>Remembers the webhooks, their encrypted addresses and what they must still hear about.</summary>
public interface IWebhookStore
{
    /// <summary>Returns the webhooks in the order of their names.</summary>
    Task<IReadOnlyList<Webhook>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Returns null when there is no address, or none that this machine can decrypt.</summary>
    Task<Uri?> FindAddressAsync(string name, CancellationToken cancellationToken);

    /// <summary>Adds a webhook or replaces the one with the same name.</summary>
    /// <param name="webhook">The webhook.</param>
    /// <param name="address">Null to keep the address.</param>
    /// <param name="audit">What to write to the audit log.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    Task SaveAsync(Webhook webhook, Uri? address, AuditEntry audit, CancellationToken cancellationToken);

    /// <summary>Removes a webhook, its address and everything it did not hear about yet.</summary>
    Task RemoveAsync(string name, AuditEntry audit, CancellationToken cancellationToken);

    /// <summary>Saves how the last attempt went, unless the webhook was removed in the meantime.</summary>
    Task SaveAttemptAsync(Webhook webhook, CancellationToken cancellationToken);

    /// <summary>Returns what webhooks have not heard about yet, oldest first.</summary>
    Task<IReadOnlyList<PendingWebhookNotice>> ListNoticesAsync(CancellationToken cancellationToken);

    Task RemoveNoticesAsync(IReadOnlyCollection<long> ids, CancellationToken cancellationToken);
}

/// <summary>An incident that a webhook must hear about.</summary>
public sealed record PendingWebhookNotice
{
    public long Id { get; init; }

    public required string WebhookName { get; init; }

    public required long IncidentId { get; init; }

    public required DateTimeOffset CreatedAtUtc { get; init; }
}
