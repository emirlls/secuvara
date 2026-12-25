using System.Net.Http.Headers;
using Secuvara.Application.Threats;
using Secuvara.Domain.Detection;

namespace Secuvara.Infrastructure.Threats;

internal sealed class HttpThreatListSource : IThreatListSource, IDisposable
{
    // The largest public lists have about 600,000 lines.
    private const int MaxBytes = 10 * 1024 * 1024;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        // The administrator decided whom to ask.
        AllowAutoRedirect = false,
        UseCookies = false,
    })
    {
        Timeout = s_timeout,
        MaxResponseContentBufferSize = MaxBytes,
    };

    public async Task<ThreatListDownload> DownloadAsync(Uri address, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Secuvara", productVersion: null));

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);

            return response.IsSuccessStatusCode
                ? new ThreatListDownload(await response.Content.ReadAsStringAsync(cancellationToken))
                : ThreatListDownload.Failed(ThreatListFailureCode.Refused, $"HTTP {(int)response.StatusCode}");
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.SecureConnectionError)
        {
            return ThreatListDownload.Failed(ThreatListFailureCode.CertificateRefused);
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            return ThreatListDownload.Failed(ThreatListFailureCode.TooLarge);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return ThreatListDownload.Failed(ThreatListFailureCode.Unreachable);
        }
        catch (InvalidOperationException)
        {
            // The answer names a character set that does not exist.
            return ThreatListDownload.Failed(ThreatListFailureCode.NotAList);
        }
    }

    public void Dispose() => _http.Dispose();
}
