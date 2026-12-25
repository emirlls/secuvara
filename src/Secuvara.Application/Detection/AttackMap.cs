using Secuvara.Application.Incidents;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Detection;

/// <summary>Shows which techniques of MITRE ATT&amp;CK the rules look for and which of them were seen.</summary>
public sealed class AttackMap(RuleAdministration rules, IIncidentReader incidents, TimeProvider timeProvider)
{
    public const int MaxDays = 90;

    /// <summary>Returns every tactic, also those that no rule looks for.</summary>
    public async Task<IReadOnlyList<MappedTactic>> CreateAsync(int days, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(days, MaxDays);

        var now = timeProvider.GetUtcNow();
        var from = now.AddDays(-days);
        var active = await incidents.ListActiveAsync(new ReportPeriod(from, now.AddTicks(1)), cancellationToken);

        return Create(
            await rules.ListAsync(cancellationToken),
            [.. active.Where(summary => summary.Incident.FirstSeenAtUtc >= from)]);
    }

    /// <param name="rules">All rules as they apply now.</param>
    /// <param name="found">The incidents to count. Those that are not attacks are left out.</param>
    public static IReadOnlyList<MappedTactic> Create(
        IReadOnlyCollection<RuleStatus> rules, IReadOnlyCollection<IncidentSummary> found)
    {
        var attacks = found.Where(summary => summary.IsAttack).ToList();
        var techniques = AttackTechniques.All
            .Select(technique => Map(technique, rules, attacks))
            .Where(mapped => mapped.Rules.Count > 0)
            .ToList();

        return
        [
            .. Enum.GetValues<AttackTactic>().Select(tactic => new MappedTactic(
                tactic, [.. techniques.Where(mapped => mapped.Technique.Tactics.Contains(tactic))])),
        ];
    }

    private static MappedTechnique Map(
        AttackTechnique technique, IEnumerable<RuleStatus> rules, IEnumerable<IncidentSummary> attacks)
    {
        var matching = rules.Where(status => status.Rule.MitreTechniques.Contains(technique.Id)).ToList();
        var ids = matching.Select(status => status.Rule.Id).ToHashSet();

        return new MappedTechnique(technique, matching, attacks.Count(summary => summary.RuleIds.Any(ids.Contains)));
    }
}

/// <param name="Tactic">What the techniques are used for.</param>
/// <param name="Techniques">Those that at least one rule looks for, even if it is turned off.</param>
public sealed record MappedTactic(AttackTactic Tactic, IReadOnlyList<MappedTechnique> Techniques);

/// <param name="Technique">The technique itself.</param>
/// <param name="Rules">The rules that look for it.</param>
/// <param name="Incidents">How many incidents it was seen in.</param>
public sealed record MappedTechnique(AttackTechnique Technique, IReadOnlyList<RuleStatus> Rules, int Incidents);
