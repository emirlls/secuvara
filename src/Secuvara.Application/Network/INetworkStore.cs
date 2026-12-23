using Secuvara.Application.Audit;
using Secuvara.Domain.Network;

namespace Secuvara.Application.Network;

public interface INetworkStore
{
    Task<IReadOnlyList<NetworkDevice>> GetDevicesAsync(CancellationToken cancellationToken);

    /// <summary>Returns the oldest approvals first.</summary>
    Task<IReadOnlyList<GatewayApproval>> GetApprovalsAsync(CancellationToken cancellationToken);

    /// <summary>Replaces what is known about all devices.</summary>
    Task SaveDevicesAsync(IReadOnlyCollection<NetworkDevice> devices, CancellationToken cancellationToken);

    Task AddApprovalAsync(GatewayApproval approval, AuditEntry audit, CancellationToken cancellationToken);

    Task RemoveApprovalAsync(GatewayApproval approval, AuditEntry audit, CancellationToken cancellationToken);
}
