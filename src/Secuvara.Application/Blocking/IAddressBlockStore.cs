using Secuvara.Application.Audit;
using Secuvara.Domain.Blocking;

namespace Secuvara.Application.Blocking;

public interface IAddressBlockStore
{
    Task<IReadOnlyList<AddressBlock>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds a block or replaces the one of the same address, and deletes those that ended.</summary>
    Task SaveAsync(AddressBlock block, AuditEntry audit, CancellationToken cancellationToken);

    /// <summary>
    /// Whether somebody signed in from the address before any of the rules noticed it. What happened
    /// since then may have been the attacker. False alarms do not count.
    /// </summary>
    Task<bool> HasSignedInBeforeAttackAsync(
        string address, IReadOnlyCollection<string> ruleIds, CancellationToken cancellationToken);

    Task RemoveAsync(string address, AuditEntry audit, CancellationToken cancellationToken);
}
