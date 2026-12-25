using System.Net;
using System.Net.NetworkInformation;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Network;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Domain.Blocking;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Blocking;

/// <summary>
/// Knows which addresses the machines shall refuse. A person decides that, or <see cref="AutomaticBlocks"/>
/// if an administrator turned it on. Only machines whose administrator allowed it obey.
/// </summary>
public sealed class AddressBlocks(
    IAddressBlockStore store,
    ISettingsStore settings,
    IPentestStore pentests,
    INetworkStore network,
    SensorDirectory sensors,
    TimeProvider timeProvider) : IDisposable
{
    /// <summary>The sensor refuses more than this as well.</summary>
    public const int MaxBlocks = 1000;

    public static readonly TimeSpan MinDuration = TimeSpan.FromHours(1);
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(30);

    private readonly SemaphoreSlim _lock = new(initialCount: 1);

    // Every sensor asks every few seconds.
    private volatile IReadOnlyList<AddressBlock>? _blocks;

    /// <summary>Returns the blocks that have not ended, the latest first.</summary>
    public async Task<IReadOnlyList<AddressBlock>> ListActiveAsync(CancellationToken cancellationToken)
    {
        if (_blocks is null)
        {
            await _lock.WaitAsync(cancellationToken);

            try
            {
                _blocks ??= await store.ListAsync(cancellationToken);
            }
            finally
            {
                _lock.Release();
            }
        }

        var now = timeProvider.GetUtcNow();
        return [.. _blocks.Where(block => block.IsActiveAt(now)).OrderByDescending(block => block.CreatedAtUtc)];
    }

    /// <summary>Returns the machines that refuse the address right now, as they reported.</summary>
    public IReadOnlyList<string> FindMachines(AddressBlock block) =>
    [
        .. sensors.GetMachines()
            .Where(machine => machine.Status is { State: SensorState.Connected, Blocking: { State: BlockingState.Working } blocking }
                && blocking.Addresses.Contains(block.Address))
            .Select(machine => machine.Name),
    ];

    /// <summary>Blocks an address, or gives its block another end.</summary>
    /// <param name="actor">Who decided it.</param>
    /// <param name="address">A single address.</param>
    /// <param name="duration">How long to block it.</param>
    /// <param name="incidentId">The incident that is the reason, or null.</param>
    /// <param name="askedFrom">The address of whoever asks, who should not lock themselves out.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<BlockError> AddAsync(
        Actor actor,
        string address,
        TimeSpan duration,
        long? incidentId,
        IPAddress? askedFrom,
        CancellationToken cancellationToken)
    {
        if (Parse(address) is not { } ip)
        {
            return BlockError.InvalidAddress;
        }

        if (duration < MinDuration || duration > MaxDuration)
        {
            return BlockError.InvalidDuration;
        }

        if (InternalNetworks.Contain(ip))
        {
            return BlockError.Internal;
        }

        // On a rented server, the gateway has a public address.
        if (IsOwn(ip, askedFrom)
            || (await network.GetDevicesAsync(cancellationToken)).Any(device => device.IsGateway && device.Address == ip.ToString()))
        {
            return BlockError.Own;
        }

        if (await IsTrustedAsync(ip, cancellationToken))
        {
            return BlockError.Trusted;
        }

        var active = await ListActiveAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var block = new AddressBlock
        {
            Address = ip.ToString(),
            IncidentId = incidentId,
            CreatedBy = actor.Name,
            CreatedAtUtc = now,
            ExpiresAtUtc = now + duration,
        };
        var before = active.FirstOrDefault(existing => existing.Address == block.Address);

        if (before is null && active.Count >= MaxBlocks)
        {
            return BlockError.TooMany;
        }

        await ChangeAsync(
            () => store.SaveAsync(
                block,
                AuditEntry.Create(
                    now, actor, AuditActions.AddressBlocked, block.Address, before is null ? null : Describe(before), Describe(block)),
                cancellationToken),
            cancellationToken);
        return BlockError.None;
    }

    /// <summary>Returns false when the address is not blocked.</summary>
    public async Task<bool> RemoveAsync(Actor actor, string address, CancellationToken cancellationToken)
    {
        var text = Normalize(address);

        if ((await ListActiveAsync(cancellationToken)).FirstOrDefault(block => block.Address == text) is not { } block)
        {
            return false;
        }

        await ChangeAsync(
            () => store.RemoveAsync(
                block.Address,
                AuditEntry.Create(
                    timeProvider.GetUtcNow(), actor, AuditActions.AddressUnblocked, block.Address, before: Describe(block)),
                cancellationToken),
            cancellationToken);
        return true;
    }

    /// <summary>Returns the form in which the address of a block is stored, or null when it is not an address.</summary>
    internal static string? Normalize(string address) => Parse(address)?.ToString();

    public void Dispose() => _lock.Dispose();

    private async Task ChangeAsync(Func<Task> change, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);

        try
        {
            await change();
            _blocks = await store.ListAsync(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Whether blocking the address would cut off the person who asks or a machine that is watched.</summary>
    private bool IsOwn(IPAddress address, IPAddress? askedFrom) =>
        address.Equals(Normalize(askedFrom))
        || sensors.GetMachines().Any(machine => address.Equals(Normalize(machine.Status.Blocking?.ConnectedFrom)))
        || NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .Any(own => address.Equals(own.Address));

    /// <summary>Whether somebody already said that what comes from the address is allowed.</summary>
    private async Task<bool> IsTrustedAsync(IPAddress address, CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;
        var now = timeProvider.GetUtcNow();

        return values.TrustedProxies
            .Concat(values.RuleExceptions.Where(exception => exception.IsActiveAt(now)).Select(exception => exception.Source).OfType<string>())
            .Concat((await pentests.ListAsync(cancellationToken)).Where(test => test.EndsAtUtc > now).SelectMany(test => test.Sources))
            .Any(network => TrustedNetwork.Parse(network).Contains(address));
    }

    // "42" is an address too, but nobody writes it like that.
    private static IPAddress? Parse(string text) =>
        text.AsSpan().ContainsAny('.', ':') && !text.Contains('%') && IPAddress.TryParse(text.Trim(), out var address)
            ? Normalize(address)
            : null;

    private static IPAddress? Normalize(IPAddress? address) =>
        address is { IsIPv4MappedToIPv6: true } ? address.MapToIPv4() : address;

    private static string Describe(AddressBlock block) => $"until {block.ExpiresAtUtc:u}";
}

public enum BlockError
{
    None,
    InvalidAddress,
    InvalidDuration,

    /// <summary>The address belongs to the own network.</summary>
    Internal,

    /// <summary>The address belongs to a machine that is watched, to its gateway or to whoever asks.</summary>
    Own,

    /// <summary>The address belongs to a trusted proxy, an exception or an authorized test.</summary>
    Trusted,
    TooMany,
}
