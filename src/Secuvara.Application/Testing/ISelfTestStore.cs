using Secuvara.Application.Audit;
using Secuvara.Domain.Testing;

namespace Secuvara.Application.Testing;

public interface ISelfTestStore
{
    /// <summary>Saves a new test, which gets its ID.</summary>
    Task AddAsync(SelfTest test, AuditEntry audit, CancellationToken cancellationToken);

    Task UpdateAsync(SelfTest test, CancellationToken cancellationToken);

    Task<SelfTest?> FindLatestAsync(CancellationToken cancellationToken);
}
