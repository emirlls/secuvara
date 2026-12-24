using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Events;
using Secuvara.Domain.Network;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Network;

/// <summary>Watches who answers in the network, and lets people say which gateways are the right ones.</summary>
public sealed class NetworkMonitor(
    INetworkStore store, EventIngestion ingestion, SensorDirectory sensors, TimeProvider timeProvider) : IDisposable
{
    private const string Source = "net/arp";

    /// <summary>Devices that were gone for so long are new when they come back.</summary>
    private static readonly TimeSpan s_memory = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _lock = new(initialCount: 1);

    public async Task<NetworkOverview> GetAsync(CancellationToken cancellationToken)
    {
        var approvals = await store.GetApprovalsAsync(cancellationToken);
        var maps = (await store.GetDevicesAsync(cancellationToken))
            .GroupBy(device => device.SensorId)
            .Select(devices => new NetworkMap(devices.Key, devices, approvals));

        return new NetworkOverview(
            [.. maps.SelectMany(map => map.Devices.Select(device => new DeviceStatus(device, map.StateOf(device))))],
            approvals);
    }

    public async Task ObserveAsync(
        long sensorId, string host, IReadOnlyCollection<Neighbor> neighbors, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var now = timeProvider.GetUtcNow();
            var map = new NetworkMap(
                sensorId,
                await store.GetDevicesAsync(sensorId, cancellationToken),
                await store.GetApprovalsAsync(cancellationToken));
            var changes = map.Observe(neighbors, now);

            if (changes.Count > 0)
            {
                await ingestion.IngestAsync(
                    new EventSource(sensorId, Source),
                    position: null,
                    [.. changes.Select(change => ToEvent(change, sensorId, host, now))],
                    cancellationToken);
            }

            // Only now, because after a crash it is better to report a change twice than never.
            await store.SaveDevicesAsync(
                sensorId, [.. map.Devices.Where(device => now - device.LastSeenAtUtc < s_memory)], cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Allows hardware for a gateway. It does not have to be in use yet, so that a backup can be prepared.</summary>
    public async Task<ApprovalResult> ApproveAsync(
        Actor actor, long sensorId, string address, string mac, CancellationToken cancellationToken)
    {
        if (HardwareAddress.Normalize(mac) is not { } normalized)
        {
            return ApprovalResult.InvalidMac;
        }

        await _lock.WaitAsync(cancellationToken);

        try
        {
            var devices = await store.GetDevicesAsync(sensorId, cancellationToken);

            if (!devices.Any(device => device.IsGateway && device.Address == address))
            {
                return ApprovalResult.UnknownGateway;
            }

            var before = await FindMacsAsync(sensorId, address, cancellationToken);

            if (!before.Contains(normalized))
            {
                var now = timeProvider.GetUtcNow();
                await store.AddApprovalAsync(
                    new GatewayApproval(sensorId, address, normalized, actor.Name, now),
                    Audit(actor, AuditActions.GatewayApproved, sensorId, address, before, [.. before, normalized]),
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
        Actor actor, long sensorId, string address, string mac, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            var normalized = HardwareAddress.Normalize(mac);
            var approval = (await store.GetApprovalsAsync(cancellationToken))
                .FirstOrDefault(approval =>
                    approval.SensorId == sensorId && approval.Address == address && approval.Mac == normalized);

            if (approval is null)
            {
                return ApprovalResult.NotApproved;
            }

            var before = await FindMacsAsync(sensorId, address, cancellationToken);
            await store.RemoveApprovalAsync(
                approval,
                Audit(actor, AuditActions.GatewayRevoked, sensorId, address, before, [.. before.Where(other => other != approval.Mac)]),
                cancellationToken);
            return ApprovalResult.Saved;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();

    private async Task<IReadOnlyList<string>> FindMacsAsync(
        long sensorId, string address, CancellationToken cancellationToken) =>
    [
        .. (await store.GetApprovalsAsync(cancellationToken))
            .Where(approval => approval.SensorId == sensorId && approval.Address == address)
            .Select(approval => approval.Mac),
    ];

    private AuditEntry Audit(
        Actor actor,
        string action,
        long sensorId,
        string address,
        IReadOnlyList<string> before,
        IReadOnlyList<string> after) =>
        AuditEntry.Create(
            timeProvider.GetUtcNow(), actor, action, Describe(sensorId, address), string.Join(", ", before), string.Join(", ", after));

    // There is nothing to confuse on this machine.
    private string Describe(long sensorId, string address) => sensorId == JoinedSensor.LocalId
        ? address
        : $"{address} ({sensors.FindName(sensorId) ?? "-"})";

    private static SecurityEvent ToEvent(NetworkChange change, long sensorId, string host, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7();

        return new SecurityEvent
        {
            Id = id,
            SensorId = sensorId,
            Type = change.Type,
            OccurredAtUtc = now,
            ObservedAtUtc = now,
            Source = Source,
            SourceRef = id.ToString(),
            Host = host,
            SourceIp = change.Address,
            Target = change.Mac,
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
