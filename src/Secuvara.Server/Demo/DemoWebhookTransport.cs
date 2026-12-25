using Secuvara.Application.Webhooks;
using Secuvara.Domain.Notifications;

namespace Secuvara.Server.Demo;

/// <summary>Sends nothing, because a message about an invented attack would frighten somebody.</summary>
internal sealed class DemoWebhookTransport : IWebhookTransport
{
    public Task<WebhookFailure?> SendAsync(Uri address, string json, CancellationToken cancellationToken) =>
        Task.FromResult<WebhookFailure?>(new WebhookFailure(WebhookFailureCode.Demo));
}
