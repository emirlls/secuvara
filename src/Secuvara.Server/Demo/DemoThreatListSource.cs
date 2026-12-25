using Secuvara.Application.Threats;

namespace Secuvara.Server.Demo;

/// <summary>Invents a list, so that the demo connects to nobody.</summary>
internal sealed class DemoThreatListSource : IThreatListSource
{
    public const string Name = "Example list";
    public const string Address = "https://lists.example.com/attackers.txt";

    public Task<ThreatListDownload> DownloadAsync(Uri address, CancellationToken cancellationToken) =>
        Task.FromResult(new ThreatListDownload("198.51.100.23\n203.0.113.77\n203.0.113.128/26\n"));
}
