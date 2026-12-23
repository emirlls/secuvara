using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Network;

namespace Secuvara.Application.Network;

/// <summary>Watches who answers in the network, and lets people say which gateways are the right ones.</summary>
public sealed class NetworkMonitor(INetworkStore store, EventIngestion ingestion, TimeProvider timeProvider) : IDisposable
{
    private const string Source = "net/arp";

    /// <summary>Devices that were gone for so long are new when they come back.</summary>
    private static readonly TimeSpan s_memory = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _lock = new(initialCount: 1);

    public async Task<NetworkOverview> GetAsync(CancellationToken cancellationToken)
    {
        var approvals = await store.GetApprovalsAsync(cancellationToken);
        var map = new NetworkMap(await store.GetDevicesAsync(cancellationToken), approvals);

        return new NetworkOverview([.. map.Devices.Select(device => new DeviceStatus(device, map.StateOf(device)))], approvals);
    }

    public async Task ObserveAsync(
        string host, IReadOnlyCollection<Neighbor> neighbors, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var now = timeProvider.GetUtcNow();
            var map = new NetworkMap(
                await store.GetDevicesAsync(cancellationToken), await store.GetApprovalsAsync(cancellationToken));
            var changes = map.Observe(neighbors, now);

            if (changes.Count > 0)
            {
                await ingestion.IngestAsync(
                    Source, position: null, [.. changes.Select(change => ToEvent(change, host, now))], cancellationToken);
            }

            // Only now, because after a crash it is better to report a change twice than never.
            await store.SaveDevicesAsync(
                [.. map.Devices.Where(device => now - device.LastSeenAtUtc < s_memory)], cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Allows hardware for a gateway. It does not have to be in use yet, so that a backup can be prepared.</summary>
    public async Task<ApprovalResult> ApproveAsync(
        Actor actor, string address, string mac, CancellationToken cancellationToken)
    {
        if (HardwareAddress.Normalize(mac) is not { } normalized)
        {
            return ApprovalResult.InvalidMac;
        }

        await _lock.WaitAsync(cancellationToken);

        try
        {
            var devices = await store.GetDevicesAsync(cancellationToken);

            if (!devices.Any(device => device.IsGateway && device.Address == address))
            {
                return ApprovalResult.UnknownGateway;
            }

            var before = await FindMacsAsync(address, cancellationToken);

            if (!before.Contains(normalized))
            {
                var now = timeProvider.GetUtcNow();
                await store.AddApprovalAsync(
                    new GatewayApproval(address, normalized, actor.Name, now),
                    Audit(actor, AuditActions.GatewayApproved, address, before, [.. before, normalized]),
                    cancellationToken);
            }

            return ApprovalResult.Saved;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<ApprovalResult> RevokeAsync(
        Actor actor, string address, string mac, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var normalized = HardwareAddress.Normalize(mac);
            var approval = (await store.GetApprovalsAsync(cancellationToken))
                .FirstOrDefault(approval => approval.Address == address && approval.Mac == normalized);

            if (approval is null)
            {
                return ApprovalResult.NotApproved;
            }

            var before = await FindMacsAsync(address, cancellationToken);
            await store.RemoveApprovalAsync(
                approval,
                Audit(actor, AuditActions.GatewayRevoked, address, before, [.. before.Where(other => other != approval.Mac)]),
                cancellationToken);
            return ApprovalResult.Saved;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private async Task<IReadOnlyList<string>> FindMacsAsync(string address, CancellationToken cancellationToken) =>
    [
        .. (await store.GetApprovalsAsync(cancellationToken))
            .Where(approval => approval.Address == address)
            .Select(approval => approval.Mac),
    ];

    private AuditEntry Audit(
        Actor actor, string action, string address, IReadOnlyList<string> before, IReadOnlyList<string> after) =>
        AuditEntry.Create(
            timeProvider.GetUtcNow(), actor, action, address, string.Join(", ", before), string.Join(", ", after));

    private static SecurityEvent ToEvent(NetworkChange change, string host, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7();

        return new SecurityEvent
        {
            Id = id,
            Type = change.Type,
            OccurredAtUtc = now,
            ObservedAtUtc = now,
            Source = Source,
            SourceRef = id.ToString(),
            Host = host,
            SourceIp = change.Address,
            Excerpt = change.Description,
        };
    }
}

/// <param name="Devices">Every device that was seen in the last weeks.</param>
/// <param name="Approvals">Includes hardware that has never been seen.</param>
public sealed record NetworkOverview(IReadOnlyList<DeviceStatus> Devices, IReadOnlyList<GatewayApproval> Approvals);

/// <param name="State">Null for a device that is not a gateway.</param>
public sealed record DeviceStatus(NetworkDevice Device, GatewayState? State);

public enum ApprovalResult
{
    Saved,
    UnknownGateway,
    InvalidMac,

    /// <summary>There is no approval that could be withdrawn.</summary>
    NotApproved,
}
