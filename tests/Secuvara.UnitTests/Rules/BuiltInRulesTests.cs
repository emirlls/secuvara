using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Infrastructure.Rules;
using static Secuvara.UnitTests.Detection.TestEvents;

namespace Secuvara.UnitTests.Rules;

public sealed class BuiltInRulesTests
{
    private static readonly IReadOnlyList<DetectionRule> s_rules = BuiltInRules.Load();

    [Fact]
    public void All_expected_rules_are_present() =>
        Assert.Equal(
            ["ARP-001", "ARP-002", "ARP-003", "AUTH-001", "AUTH-002", "AUTH-003", "AUTH-004", "AUTH-005", "AV-001", "AV-002", "HOST-001", "HOST-002", "HOST-003", "HOST-004", "HOST-005", "HOST-006", "HOST-007", "HOST-008", "HOST-009", "HOST-010", "HOST-011", "HOST-012", "NET-001", "SCAN-001", "SELF-001", "SELF-002", "SELF-003", "WEB-001", "WEB-002", "WEB-003", "WEB-004", "WEB-005", "WEB-006"],
            s_rules.Select(rule => rule.Id).Order());

    [Fact]
    public void The_rules_and_the_known_techniques_of_ATTACK_fit_together() =>
        Assert.Equal(
            s_rules.SelectMany(rule => rule.MitreTechniques).Distinct().Order(StringComparer.Ordinal),
            AttackTechniques.All.Select(technique => technique.Id));

    [Theory]
    [InlineData("en")]
    [InlineData("tr")]
    public void Every_rule_is_explained_in_every_language(string language)
    {
        var texts = BuiltInRules.LoadTexts()[language];

        Assert.Equal(s_rules.Select(rule => rule.Id).Order(), texts.Keys.Order());
        Assert.All(texts.Values, text =>
        {
            Assert.NotEmpty(text.Title);
            Assert.NotEmpty(text.Description);
            Assert.NotEmpty(text.Advice);
        });
    }

    [Fact]
    public void Password_guessing_is_detected() =>
        Assert.Equal(["AUTH-001"], Detect(Failures(10, secondsApart: 1)));

    [Fact]
    public void Password_guessing_without_a_known_address_is_detected() =>
        Assert.Equal(["AUTH-001"], Detect(Failures(10, secondsApart: 1, ip: null)));

    [Fact]
    public void Nine_failures_are_not_reported() =>
        Assert.Empty(Detect(Failures(9, secondsApart: 1)));

    [Fact]
    public void Slow_failures_are_not_reported() =>
        Assert.Empty(Detect(Failures(20, secondsApart: 60)));

    [Fact]
    public void Trying_many_accounts_is_detected() =>
        Assert.Equal(["AUTH-002"], Detect([.. Enumerable.Range(0, 8).Select(i => Failure(i * 60, user: $"user{i}"))]));

    [Fact]
    public void Seven_accounts_are_not_reported() =>
        Assert.Empty(Detect([.. Enumerable.Range(0, 7).Select(i => Failure(i * 60, user: $"user{i}"))]));

    [Fact]
    public void A_guessed_password_is_detected() =>
        Assert.Contains("AUTH-003", Detect([.. Failures(10, secondsApart: 1), Success(11)]));

    [Fact]
    public void A_forgotten_password_is_not_reported() =>
        Assert.Empty(Detect([.. Failures(4, secondsApart: 5), Success(30)]));

    [Fact]
    public void A_login_without_a_known_address_is_not_linked_to_failures() =>
        Assert.DoesNotContain(
            "AUTH-003", Detect([.. Failures(10, secondsApart: 1, ip: null), Success(11, ip: null)]));

    [Fact]
    public void A_cleared_log_is_reported() =>
        Assert.Equal(["SELF-002"], Detect(Create(EventTypes.LogCleared, 0)));

    [Fact]
    public void Lost_visibility_is_reported() =>
        Assert.Equal(["SELF-001"], Detect(Create(EventTypes.VisibilityLost, 0)));

    [Fact]
    public void Too_little_storage_is_reported() =>
        Assert.Equal(["SELF-003"], Detect(Create(EventTypes.StorageNearlyFull, 0)));

    [Fact]
    public void A_normal_login_is_not_reported() =>
        Assert.Empty(Detect(Success(0)));

    [Fact]
    public void Searching_for_hidden_pages_is_detected() =>
        Assert.Equal(["WEB-002"], Detect(Missing(30, i => $"/{i}")));

    [Fact]
    public void One_broken_link_is_not_reported() =>
        Assert.Empty(Detect(Missing(100, _ => "/favicon.ico")));

    [Theory]
    [InlineData(EventTypes.WebScanner, "WEB-001")]
    [InlineData(EventTypes.WebInjection, "WEB-003")]
    [InlineData(EventTypes.WebTraversal, "WEB-004")]
    [InlineData(EventTypes.WebExposure, "WEB-005")]
    [InlineData(EventTypes.WebUploadedScript, "WEB-006")]
    [InlineData(EventTypes.AdministratorAdded, "HOST-001")]
    [InlineData(EventTypes.ServiceAdded, "HOST-002")]
    [InlineData(EventTypes.TaskAdded, "HOST-003")]
    [InlineData(EventTypes.AutorunAdded, "HOST-006")]
    [InlineData(EventTypes.SshKeyAdded, "HOST-009")]
    [InlineData(EventTypes.LibraryPreloaded, "HOST-010")]
    [InlineData(EventTypes.WebServerShell, "HOST-004")]
    [InlineData(EventTypes.CredentialsRead, "HOST-011")]
    [InlineData(EventTypes.WmiConsumerAdded, "HOST-012")]
    [InlineData(EventTypes.ScriptUploaded, "HOST-005")]
    [InlineData(EventTypes.GatewayChanged, "ARP-001")]
    [InlineData(EventTypes.GatewayShared, "ARP-002")]
    [InlineData(EventTypes.ThreatFound, "AV-001")]
    [InlineData(EventTypes.ProtectionDisabled, "AV-002")]
    [InlineData(EventTypes.SuspiciousCommand, "HOST-007")]
    [InlineData(EventTypes.SuspiciousPowerShell, "HOST-008")]
    public void A_single_event_is_enough(string type, string ruleId) =>
        Assert.Equal([ruleId], Detect(Create(type, 0, Attacker)));

    [Fact]
    public void Only_connections_to_listed_addresses_are_reported()
    {
        var engine = new DetectionEngine(s_rules, isListed: address => address == Attacker);

        Assert.Empty(engine.Process(Create(EventTypes.ConnectionOpened, 0, "198.51.100.1", target: "x.exe")));
        Assert.Equal(
            "NET-001",
            Assert.Single(engine.Process(Create(EventTypes.ConnectionOpened, 1, Attacker, target: "x.exe"))).Alert.RuleId);
    }

    [Fact]
    public void An_address_that_keeps_changing_is_detected()
    {
        Assert.Empty(Detect(Changes(3)));
        Assert.Equal(["ARP-003"], Detect(Changes(4)));

        static SecurityEvent[] Changes(int count) =>
            [.. Enumerable.Range(0, count).Select(i => Create(EventTypes.AddressChanged, i * 60, Attacker))];
    }

    [Fact]
    public void Trying_many_ports_is_detected()
    {
        Assert.Empty(Detect(Blocked(7, i => $"tcp/{i}")));
        Assert.Equal(["SCAN-001"], Detect(Blocked(8, i => $"tcp/{i}")));
    }

    // The internet knocks on a few well-known ports all day.
    [Fact]
    public void The_same_ports_again_and_again_are_not_a_scan() =>
        Assert.Empty(Detect(Blocked(300, i => $"tcp/{i % 5}")));

    [Fact]
    public void Every_change_on_the_machine_stays_in_the_evidence()
    {
        var engine = new DetectionEngine(s_rules);
        var events = Enumerable.Range(0, 2)
            .Select(i => Create(EventTypes.AdministratorAdded, i, user: "anna", target: $"new{i}")).ToList();

        var alert = events.SelectMany(engine.Process).Select(d => d.Alert).Distinct().Single();

        Assert.Equal(events.Select(e => e.Id), alert.EvidenceIds);
    }

    [Fact]
    public void The_changes_of_two_accounts_are_kept_apart() =>
        Assert.Equal(
            ["HOST-001", "HOST-001"],
            Detect(
                Create(EventTypes.AdministratorAdded, 0, user: "anna"),
                Create(EventTypes.AdministratorAdded, 1, user: "bert")));

    private static SecurityEvent[] Blocked(int count, Func<int, string> port) =>
        [.. Enumerable.Range(0, count).Select(i => Create(EventTypes.ConnectionBlocked, i, Attacker, target: port(i)))];

    private static SecurityEvent[] Missing(int count, Func<int, string> target) =>
        [.. Enumerable.Range(0, count).Select(i => Create(EventTypes.WebMissing, i, Attacker, target: target(i)))];

    private static SecurityEvent[] Failures(int count, double secondsApart, string? ip = Attacker) =>
        [.. Enumerable.Range(0, count).Select(i => Failure(i * secondsApart, ip))];

    private static IEnumerable<string> Detect(params SecurityEvent[] events)
    {
        var engine = new DetectionEngine(s_rules);
        return [.. events.SelectMany(engine.Process).Where(d => d.IsNew).Select(d => d.Alert.RuleId).Order()];
    }
}
