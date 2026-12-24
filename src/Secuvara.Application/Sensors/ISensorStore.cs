using Secuvara.Application.Audit;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Sensors;

public interface ISensorStore
{
    Task<IReadOnlyList<JoinedSensor>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Returns the sensor with the ID it was given.</summary>
    Task<JoinedSensor> AddAsync(JoinedSensor sensor, AuditEntry audit, CancellationToken cancellationToken);

    /// <summary>Forgets the sensor and how far it was read. What it reported stays.</summary>
    Task RemoveAsync(long id, AuditEntry audit, CancellationToken cancellationToken);
}
