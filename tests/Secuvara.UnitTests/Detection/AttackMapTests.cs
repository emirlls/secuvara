using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Testing;
using Secuvara.Infrastructure.Rules;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Detection;

public sealed class AttackMapTests
{
    private static readonly IReadOnlyList<DetectionRule> s_rules = BuiltInRules.Load();

    [Fact]
    public void Every_tactic_is_listed_even_if_no_rule_looks_for_it()
    {
        var map = Map();

        Assert.Equal(Enum.GetValues<AttackTactic>(), map.Select(mapped => mapped.Tactic));
        Assert.Empty(map.Single(mapped => mapped.Tactic == AttackTactic.Exfiltration).Techniques);
    }

    [Fact]
    public void A_technique_appears_under_each_of_its_tactics() =>
        Assert.Equal(
            [AttackTactic.InitialAccess, AttackTactic.Persistence, AttackTactic.PrivilegeEscalation, AttackTactic.Stealth],
            Map().Where(mapped => mapped.Techniques.Any(t => t.Technique.Id == "T1078")).Select(mapped => mapped.Tactic));

    [Fact]
    public void An_incident_counts_once_however_many_of_its_rules_look_for_the_technique() =>
        Assert.Equal(1, Find("T1190", Summary(rules: ["WEB-003", "WEB-004"])).Incidents);

    [Fact]
    public void Authorized_tests_do_not_count()
    {
        var pentest = new Pentest
        {
            Name = "test",
            StartsAtUtc = Start,
            EndsAtUtc = Start,
            Sources = [Attacker],
            AuthorizedBy = "anna",
        };

        Assert.Equal(0, Find("T1190", Summary(pentest, "WEB-003")).Incidents);
    }

    private static MappedTechnique Find(string id, params IncidentSummary[] found) =>
        Map(found).SelectMany(mapped => mapped.Techniques).First(mapped => mapped.Technique.Id == id);

    private static IReadOnlyList<MappedTactic> Map(params IncidentSummary[] found) =>
        AttackMap.Create([.. s_rules.Select(rule => new RuleStatus(rule, IsEnabled: true, Threshold: null, Exceptions: 0))], found);

    private static IncidentSummary Summary(Pentest? pentest = null, params string[] rules) => new(
        Incident.Open(1, Assert.Single(new DetectionEngine(s_rules).Process(Create(EventTypes.WebInjection, 0, Attacker))).Alert),
        rules,
        pentest);
}
