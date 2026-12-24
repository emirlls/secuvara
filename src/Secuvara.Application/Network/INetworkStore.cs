using Secuvara.Application.Audit;
using Secuvara.Domain.Network;

namespace Secuvara.Application.Network;

public interface INetworkStore
{
    Task<IReadOnlyList<NetworkDevice>> GetDevicesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<NetworkDevice>> GetDevicesAsync(long sensorId, CancellationToken cancellationToken);

    /// <summary>Returns the approvals for all sensors, the oldest first.</summary>
    Task<IReadOnlyList<GatewayApproval>> GetApprovalsAsync(CancellationToken cancellationToken);

    /// <summary>Replaces what is known about all devices that a sensor sees.</summary>
    Task SaveDevicesAsync(
        long sensorId, IReadOnlyCollection<NetworkDevice> devices, CancellationToken cancellationToken);

    Task AddApprovalAsync(GatewayApproval approval, AuditEntry audit, CancellationToken cancellationToken);

    Task RemoveApprovalAsync(GatewayApproval approval, AuditEntry audit, CancellationToken cancellationToken);
}
