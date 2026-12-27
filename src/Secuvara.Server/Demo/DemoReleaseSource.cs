using Secuvara.Application.Updates;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Demo;

/// <summary>Knows no newer version, so that the demo connects to nobody.</summary>
internal sealed class DemoReleaseSource : IReleaseSource
{
    public Task<SoftwareVersion?> FindLatestAsync(CancellationToken cancellationToken) =>
        Task.FromResult<SoftwareVersion?>(null);
}
