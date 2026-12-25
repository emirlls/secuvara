using System.Net.Http.Headers;
using System.Text;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Notifications;

namespace Secuvara.Infrastructure.Webhooks;

internal sealed class HttpWebhookTransport : IWebhookTransport, IDisposable
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(15);

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        // A message must not end up anywhere else than where somebody wanted it.
        AllowAutoRedirect = false,
        UseCookies = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = s_timeout,
    };

    // Exceptions are not passed on, because they could contain the address.
    public async Task<WebhookFailure?> SendAsync(Uri address, string json, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Secuvara", productVersion: null));

        try
        {
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

            return response.IsSuccessStatusCode
                ? null
                : new WebhookFailure(WebhookFailureCode.Refused, $"HTTP {(int)response.StatusCode}");
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            return new WebhookFailure(WebhookFailureCode.CertificateRefused);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return new WebhookFailure(WebhookFailureCode.Unreachable);
        }
    }

    public void Dispose() => _http.Dispose();
}
