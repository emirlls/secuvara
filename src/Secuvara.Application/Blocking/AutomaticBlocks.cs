using Secuvara.Application.Access;
using Secuvara.Application.Settings;

namespace Secuvara.Application.Blocking;

/// <summary>
/// Blocks the source of an attack on logins without waiting for a person, if an administrator turned
/// that on. Each alert leads to one block at most, so that nothing comes back after somebody removed it.
/// </summary>
public sealed class AutomaticBlocks(
    AddressBlocks blocks, IAddressBlockStore store, ISettingsStore settings, TimeProvider timeProvider)
{
    /// <summary>Leaves room for the blocks that people decide on.</summary>
    public const int MaxBlocks = AddressBlocks.MaxBlocks / 2;

    /// <summary>
    /// Only attacks on logins. Their source must answer, so it cannot be forged like that of a port
    /// scan. The rules for websites also match search engines, and visitors whom another website sent.
    /// </summary>
    public static IReadOnlyList<string> RuleIds { get; } = ["AUTH-001", "AUTH-002", "AUTH-003", "AUTH-005"];

    /// <summary>Older attacks are over. They show up when a sensor catches up with its logs.</summary>
    private static readonly TimeSpan s_maxAge = TimeSpan.FromHours(1);

    /// <summary>Blocks the source of a new alert if that is wanted.</summary>
    public async Task<AutomaticBlockResult> HandleAsync(SourceAlert alert, CancellationToken cancellationToken)
    {
        var values = (await settings.GetAsync(cancellationToken)).Values;

        if (!values.BlocksAutomatically
            || !RuleIds.Contains(alert.RuleId)
            || alert.LastEventAtUtc < timeProvider.GetUtcNow() - s_maxAge)
        {
            return AutomaticBlockResult.NotMeant;
        }

        var active = await blocks.ListActiveAsync(cancellationToken);

        // Whoever chose another end had a reason.
        if (active.Any(block => block.Address == AddressBlocks.Normalize(alert.SourceIp)))
        {
            return AutomaticBlockResult.NotMeant;
        }

        if (active.Count(block => Actor.IsRule(block.CreatedBy)) >= MaxBlocks)
        {
            return AutomaticBlockResult.TooMany;
        }

        if (await store.HasSignedInBeforeAttackAsync(alert.SourceIp, RuleIds, cancellationToken))
        {
            return AutomaticBlockResult.Known;
        }

        return await blocks.AddAsync(
            Actor.FromRule(alert.RuleId),
            alert.SourceIp,
            TimeSpan.FromHours(values.AutomaticBlockHours),
            alert.IncidentId,
            askedFrom: null,
            cancellationToken) switch
        {
            BlockError.None => AutomaticBlockResult.Blocked,
            BlockError.TooMany => AutomaticBlockResult.TooMany,
            _ => AutomaticBlockResult.Protected,
        };
    }
}

public enum AutomaticBlockResult
{
    /// <summary>It is turned off, the alert is not a reason, or the address is blocked already.</summary>
    NotMeant,
    Blocked,

    /// <summary>
    /// Somebody signed in from the address before it attacked. More likely, a program there uses an
    /// outdated password.
    /// </summary>
    Known,

    /// <summary>The address is internal, belongs to a watched machine or is trusted.</summary>
    Protected,
    TooMany,
}
