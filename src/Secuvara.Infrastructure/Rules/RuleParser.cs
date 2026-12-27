using System.Globalization;
using System.Text.RegularExpressions;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Secuvara.Infrastructure.Rules;

/// <summary>Turns YAML into a rule and refuses anything it does not fully understand.</summary>
internal static partial class RuleParser
{
    private const int MaxCount = 1000;
    private static readonly TimeSpan s_maxDuration = TimeSpan.FromHours(24);

    private static readonly HashSet<string> s_eventTypes =
    [
        EventTypes.AuthenticationFailure,
        EventTypes.AuthenticationSuccess,
        EventTypes.LogCleared,
        EventTypes.WebScanner,
        EventTypes.WebMissing,
        EventTypes.WebInjection,
        EventTypes.WebTraversal,
        EventTypes.WebExposure,
        EventTypes.WebUploadedScript,
        EventTypes.ConnectionBlocked,
        EventTypes.AdministratorAdded,
        EventTypes.ServiceAdded,
        EventTypes.TaskAdded,
        EventTypes.AutorunAdded,
        EventTypes.SshKeyAdded,
        EventTypes.LibraryPreloaded,
        EventTypes.WmiConsumerAdded,
        EventTypes.CredentialsRead,
        EventTypes.ConnectionOpened,
        EventTypes.WebServerShell,
        EventTypes.ScriptUploaded,
        EventTypes.GatewayChanged,
        EventTypes.GatewayShared,
        EventTypes.AddressChanged,
        EventTypes.VisibilityLost,
        EventTypes.StorageNearlyFull,
        EventTypes.ThreatFound,
        EventTypes.ProtectionDisabled,
        EventTypes.SuspiciousCommand,
        EventTypes.SuspiciousPowerShell,
    ];

    private static readonly IDeserializer s_deserializer = new DeserializerBuilder()
        .WithNamingConvention(CamelCaseNamingConvention.Instance)
        .WithDuplicateKeyChecking()
        .Build();

    public static DetectionRule Parse(string yaml)
    {
        try
        {
            return ToRule(s_deserializer.Deserialize<RuleFile>(yaml) ?? throw new InvalidRuleException("The rule is empty."));
        }
        catch (YamlException exception)
        {
            throw new InvalidRuleException($"The rule is not valid YAML: {exception.Message}", exception);
        }
    }

    private static DetectionRule ToRule(RuleFile file)
    {
        var id = Required(file.Id, "id");

        if (!IdPattern().IsMatch(id))
        {
            throw new InvalidRuleException($"'{id}' is not a valid rule ID.");
        }

        var outcome = ParseEnum<AttackOutcome>(file.Outcome, "outcome");

        if (outcome == AttackOutcome.Confirmed)
        {
            throw new InvalidRuleException("Only a person can confirm an attack.");
        }

        return new DetectionRule
        {
            Id = id,
            Version = InRange(file.Version, 1, int.MaxValue, "version"),
            Severity = ParseEnum<Severity>(file.Severity, "severity"),
            Confidence = ParseEnum<Confidence>(file.Confidence, "confidence"),
            Stage = ParseEnum<AttackStage>(file.Stage, "stage"),
            Outcome = outcome,
            GroupBy = ParseEnum<RuleGrouping>(file.GroupBy, "groupBy"),
            AllowUnknownSource = file.AllowUnknownSource,
            Cooldown = ParseDuration(file.Cooldown, "cooldown"),
            Condition = ParseCondition(file),
            MitreTechniques = file.Mitre,
        };
    }

    private static RuleCondition ParseCondition(RuleFile file) => Required(file.Type, "type") switch
    {
        "match" => new MatchCondition(ParseEventType(file.Event, "event")),
        "listed" => new ListedCondition(ParseEventType(file.Event, "event")),
        // How far back an account's familiar sources are remembered. It is longer than any duration
        // the rule grammar allows, so it is fixed here rather than read from the rule.
        "novelty" => new NoveltyCondition(ParseEventType(file.Event, "event"), TimeSpan.FromDays(90)),
        "threshold" => new ThresholdCondition(
            ParseEventType(file.Event, "event"),
            InRange(file.Count, 2, MaxCount, "count"),
            ParseDuration(file.Within, "within"),
            file.Distinct is null ? null : ParseEnum<EventField>(file.Distinct, "distinct")),
        "sequence" => new SequenceCondition(
            ParseEventType(file.Event, "event"),
            InRange(file.Count, 1, MaxCount, "count"),
            ParseEventType(file.FollowedBy, "followedBy"),
            ParseDuration(file.Within, "within")),
        var type => throw new InvalidRuleException($"'{type}' is not a known rule type."),
    };

    private static string ParseEventType(string? value, string field) =>
        s_eventTypes.Contains(Required(value, field))
            ? value!
            : throw new InvalidRuleException($"'{value}' is not a known event type.");

    private static T ParseEnum<T>(string? value, string field) where T : struct, Enum =>
        Required(value, field).All(char.IsAsciiLetter) && Enum.TryParse<T>(value, ignoreCase: true, out var parsed)
            ? parsed
            : throw new InvalidRuleException($"'{value}' is not a valid value for '{field}'.");

    private static int InRange(int? value, int minimum, int maximum, string field) =>
        value >= minimum && value <= maximum
            ? value.Value
            : throw new InvalidRuleException($"'{field}' must be between {minimum} and {maximum}.");

    private static TimeSpan ParseDuration(string? value, string field)
    {
        var match = DurationPattern().Match(Required(value, field));

        if (!match.Success)
        {
            throw new InvalidRuleException($"'{field}' must be a duration such as 30s, 5m or 1h.");
        }

        var amount = int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        var duration = match.Groups[2].Value switch
        {
            "s" => TimeSpan.FromSeconds(amount),
            "m" => TimeSpan.FromMinutes(amount),
            _ => TimeSpan.FromHours(amount),
        };

        return duration <= s_maxDuration
            ? duration
            : throw new InvalidRuleException($"'{field}' must not be longer than 24 hours.");
    }

    private static string Required(string? value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new InvalidRuleException($"'{field}' is missing.") : value;

    [GeneratedRegex(@"\A[A-Z]{2,10}-[0-9]{3}\z")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\A([1-9][0-9]{0,4})([smh])\z")]
    private static partial Regex DurationPattern();
}
