using Secuvara.Domain.Detection;

namespace Secuvara.Application.Threats;

public interface IThreatListSource
{
    Task<ThreatListDownload> DownloadAsync(Uri address, CancellationToken cancellationToken);
}

/// <param name="Text">What the address answered, or null when that failed.</param>
/// <param name="Failure">Why it failed.</param>
/// <param name="Detail">The status of the answer, if there was one.</param>
public sealed record ThreatListDownload(string? Text, ThreatListFailureCode? Failure = null, string? Detail = null)
{
    public static ThreatListDownload Failed(ThreatListFailureCode failure, string? detail = null) =>
        new(Text: null, failure, detail);
}
