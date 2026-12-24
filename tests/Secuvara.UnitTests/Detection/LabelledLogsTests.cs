using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Web;
using Secuvara.Infrastructure.Rules;
using Secuvara.Sensor.Parsing;

namespace Secuvara.UnitTests.Detection;

/// <summary>Measures how much of <see cref="LabelledLogs"/> is found. The README publishes the result.</summary>
public sealed class LabelledLogsTests(ITestOutputHelper output)
{
    /// <summary>
    /// Attacks that are not found, on purpose, because ordinary visitors look the same.
    /// </summary>
    private static readonly string[] s_knownMisses =
    [
        // A visitor who is not signed in may be refused many times.
        "a word list against a site that forbids",
        // Whoever searches for O'Reilly sends one, too.
        "a single quote to cause an error",
        // The internet is full of machines that try a port now and then.
        "a very slow scan",
    ];

    [Fact]
    public void Attacks_are_found_except_for_the_known_misses()
    {
        var attacks = LabelledLogs.All.Where(log => log.Rule is not null).ToList();
        var missed = attacks.Where(log => !Detect(log).Contains(log.Rule!)).Select(log => log.Name).ToList();

        output.WriteLine($"Found {attacks.Count - missed.Count} of {attacks.Count} attacks.");

        Assert.Equal(s_knownMisses, missed);
    }

    [Fact]
    public void Ordinary_days_cause_no_alerts() =>
        Assert.Empty(LabelledLogs.All.Where(log => log.Rule is null && Detect(log).Count > 0).Select(log => log.Name));

    private static HashSet<string> Detect(LabelledLog log)
    {
        var engine = new DetectionEngine(BuiltInRules.LoadCatalog().Rules);

        return
        [
            .. log.Lines
                .SelectMany((line, i) => Read(log.Log, line.Text, LabelledLogs.Start.AddSeconds(line.Second), $"{i}"))
                .SelectMany(engine.Process)
                .Select(detection => detection.Alert.RuleId),
        ];
    }

    private static IEnumerable<SecurityEvent> Read(LogKind log, string text, DateTimeOffset time, string reference)
    {
        var collected = log switch
        {
            LogKind.Sshd => SshdMessageParser.Parse(text) is { } login
                ? new CollectedEvent(login.Type, time, reference, login.SourceIp, login.User, text)
                : null,
            LogKind.Windows => WindowsSecurityEventParser.Parse(text)
                ?? WindowsCommandEventParser.Parse(text)
                ?? WindowsPowerShellEventParser.Parse(text),
            LogKind.Accounts => AccountMessageParser.Parse(text) is { } added
                ? new CollectedEvent("account.administrator-added", time, reference, null, added.By, text)
                : null,
            LogKind.Firewall => new KernelFirewallParser(new BlockedConnections(TimeProvider.System)).Parse(text, time, reference),
            _ => new CombinedLogParser().Parse(text, reference)
                ?? throw new InvalidOperationException($"The parser does not understand: {text}"),
        };

        if (collected is null)
        {
            return [];
        }

        var types = collected.Web is { } web
            ? WebRequestClassifier.Classify(new WebRequest(web.Method, web.Target, web.Status, web.UserAgent))
            : [collected.Type];

        return types.Select(type => new SecurityEvent
        {
            Id = Guid.NewGuid(),
            Type = type,
            OccurredAtUtc = time,
            ObservedAtUtc = time,
            Source = "test",
            SourceRef = $"{reference}#{type}",
            Host = "server-1",
            SourceIp = collected.SourceIp,
            User = collected.User,
            Target = collected.Web?.Target ?? collected.Target,
        });
    }
}
