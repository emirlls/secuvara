using System.Net;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor.Blocking;

/// <summary>
/// Makes the firewall refuse what the server asks for. Without a firewall, which is only there when
/// an administrator of this machine allowed it, nothing happens. Not safe for concurrent use.
/// </summary>
internal sealed partial class AddressBlocking(
    IEnumerable<IAddressFirewall> firewalls,
    ServerHost server,
    TimeProvider timeProvider,
    ILogger<AddressBlocking> logger)
{
    // What a server in the wrong hands can do is limited here as well.
    private const int MaxBlocks = 1000;
    private static readonly TimeSpan s_maxDuration = TimeSpan.FromDays(30);

    // The server refuses these too, but this machine should not depend on that.
    private static readonly IPNetwork[] s_internal =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12",
            "192.168.0.0/16", "224.0.0.0/3", "::/128", "::1/128", "fc00::/7", "fe80::/10", "ff00::/8",
        }.Select(IPNetwork.Parse),
    ];

    /// <summary>The time that a message takes makes each remaining time a little different.</summary>
    private static readonly TimeSpan s_tolerance = TimeSpan.FromMinutes(1);

    /// <summary>Somebody who loads the rules of the firewall again removes ours without noticing.</summary>
    private static readonly TimeSpan s_repeatAfter = TimeSpan.FromMinutes(5);

    private readonly IAddressFirewall? _firewall = firewalls.FirstOrDefault();
    private readonly long _startedAt = timeProvider.GetTimestamp();

    private Dictionary<IPAddress, TimeSpan> _applied = [];
    private TimeSpan? _appliedAt;

    public BlockingState State { get; private set; } = BlockingState.TurnedOff;

    /// <summary>The addresses that the firewall refuses.</summary>
    public IEnumerable<string> Addresses =>
        State == BlockingState.Working ? _applied.Keys.Select(address => address.ToString()) : [];

    // Not the time of day, which somebody can change.
    private TimeSpan Now => timeProvider.GetElapsedTime(_startedAt);

    /// <summary>Removes what an earlier run may have left and finds out whether blocking works.</summary>
    public Task StartAsync(CancellationToken cancellationToken) => EnforceAsync([], cancellationToken);

    /// <summary>Does what the server asks for. Returns whether other addresses are refused than before.</summary>
    public async Task<bool> UpdateAsync(IEnumerable<Block> blocks, CancellationToken cancellationToken)
    {
        if (_firewall is null)
        {
            return false;
        }

        var servers = await server.FindAddressesAsync(cancellationToken);
        Dictionary<IPAddress, TimeSpan> wanted = [];

        foreach (var block in blocks.Take(MaxBlocks))
        {
            if (IPAddress.TryParse(block.Address, out var address)
                && !address.IsIPv4MappedToIPv6
                && !s_internal.Any(network => network.Contains(address))
                && !servers.Contains(address)
                && block.Remaining?.ToTimeSpan() is { } remaining
                && remaining > TimeSpan.Zero)
            {
                wanted[address] = Now + (remaining < s_maxDuration ? remaining : s_maxDuration);
            }
        }

        return await EnforceAsync(wanted, cancellationToken);
    }

    /// <summary>Ends what has to end while the server cannot be reached.</summary>
    public Task ExpireAsync(CancellationToken cancellationToken) => EnforceAsync(
        _applied.Where(block => block.Value > Now).ToDictionary(), cancellationToken);

    /// <summary>Refuses nobody any more. Without the sensor, nobody could end a block early.</summary>
    public Task StopAsync(CancellationToken cancellationToken) => EnforceAsync([], cancellationToken);

    private async Task<bool> EnforceAsync(Dictionary<IPAddress, TimeSpan> wanted, CancellationToken cancellationToken)
    {
        if (_firewall is null)
        {
            return false;
        }

        var isSame = IsSame(wanted, _applied);

        if (isSame && _appliedAt is { } at && (wanted.Count == 0 || Now - at < s_repeatAfter))
        {
            return false;
        }

        try
        {
            await _firewall.ApplyAsync(
                [.. wanted.Select(block => new BlockedAddress(block.Key, block.Value - Now))], cancellationToken);

            (_applied, _appliedAt) = (wanted, Now);
            Report(BlockingState.Working, exception: null);
            return !isSame;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Tried again with the next heartbeat.
            _appliedAt = null;
            Report(exception is NoFirewallException ? BlockingState.NoFirewall : BlockingState.Failed, exception);
            return false;
        }
    }

    private static bool IsSame(Dictionary<IPAddress, TimeSpan> one, Dictionary<IPAddress, TimeSpan> other) =>
        one.Count == other.Count
        && one.All(block => other.TryGetValue(block.Key, out var end) && (end - block.Value).Duration() < s_tolerance);

    // Only changes are logged, because it is tried every few seconds.
    private void Report(BlockingState state, Exception? exception)
    {
        if (State != state && exception is not null)
        {
            LogFailed(exception);
        }

        State = state;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The firewall cannot be told to block addresses. Trying again.")]
    private partial void LogFailed(Exception exception);
}
