using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Webhooks;

public interface IWebhookTransport
{
    /// <summary>Posts a message. Returns null when the other side accepted it.</summary>
    /// <param name="address">Secret, so it must not appear in logs or failures.</param>
    /// <param name="json">The message.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    Task<WebhookFailure?> SendAsync(Uri address, string json, CancellationToken cancellationToken);
}

/// <param name="Code">What went wrong.</param>
/// <param name="Detail">The status of the answer, if there was one.</param>
public sealed record WebhookFailure(WebhookFailureCode Code, string? Detail = null);
