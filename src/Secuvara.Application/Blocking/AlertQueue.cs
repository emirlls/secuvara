using System.Net;
using System.Threading.Channels;
using Secuvara.Domain.Detection;

namespace Secuvara.Application.Blocking;

/// <summary>
/// Hands new alerts from detection to <see cref="AutomaticBlocks"/>, so that neither waits for the other.
/// </summary>
public sealed class AlertQueue
{
    // Far more than there are at once. Nobody blocks that many addresses anyway.
    private const int Capacity = 10_000;

    private readonly Channel<SourceAlert> _alerts = Channel.CreateBounded<SourceAlert>(
        new BoundedChannelOptions(Capacity) { FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>Takes copies, because detection keeps changing its alerts.</summary>
    public void Add(IEnumerable<Alert> alerts)
    {
        foreach (var alert in alerts)
        {
            if (IPAddress.TryParse(alert.SourceIp, out _))
            {
                _alerts.Writer.TryWrite(new SourceAlert(
                    alert.RuleId, alert.SourceIp!, alert.IncidentId, alert.LastEventAtUtc));
            }
        }
    }

    public IAsyncEnumerable<SourceAlert> ReadAllAsync(CancellationToken cancellationToken) =>
        _alerts.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>What an alert says about the address it came from.</summary>
public sealed record SourceAlert(string RuleId, string SourceIp, long IncidentId, DateTimeOffset LastEventAtUtc);
