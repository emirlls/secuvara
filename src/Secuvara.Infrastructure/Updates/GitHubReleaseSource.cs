using System.Net.Http.Headers;
using System.Text.Json;
using Secuvara.Application.Updates;
using Secuvara.Domain.Sensors;

namespace Secuvara.Infrastructure.Updates;

/// <summary>Asks GitHub for the newest release. The question contains nothing about this machine, not even its version.</summary>
/// <param name="address">Where to ask.</param>
internal sealed class GitHubReleaseSource(Uri address) : IReleaseSource, IDisposable
{
    public static readonly Uri DefaultAddress = new("https://api.github.com/repos/emirlls/secuvara/releases/latest");

    private const int MaxBytes = 1024 * 1024;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false })
    {
        Timeout = s_timeout,
        MaxResponseContentBufferSize = MaxBytes,
    };

    public async Task<SoftwareVersion?> FindLatestAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Secuvara", productVersion: null));

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var release = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));

            return release.RootElement is { ValueKind: JsonValueKind.Object } root
                && root.TryGetProperty("tag_name", out var tag)
                && tag.ValueKind == JsonValueKind.String
                && SoftwareVersion.TryParse(tag.GetString()!.TrimStart('v'), out var version)
                    ? version
                    : null;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or InvalidOperationException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    public void Dispose() => _http.Dispose();
}
