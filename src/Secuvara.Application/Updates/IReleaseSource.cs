using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Updates;

public interface IReleaseSource
{
    /// <summary>Returns the newest version that was published, or null when nobody answers.</summary>
    Task<SoftwareVersion?> FindLatestAsync(CancellationToken cancellationToken);
}
