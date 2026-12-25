using Secuvara.Domain.Detection;

namespace Secuvara.Domain.Incidents;

/// <summary>Related alerts, told as one story.</summary>
public sealed class Incident
{
    /// <summary>A quiet period after which the same source starts a new incident.</summary>
    public static readonly TimeSpan CorrelationWindow = TimeSpan.FromHours(24);

    /// <summary>Keeps one incident from connecting everything with everything.</summary>
    private const int MaxLinks = 50;

    private const int MaxHosts = 200;
    private const int NamedHosts = 2;

    private Incident()
    {
    }

    public long Id { get; private set; }

    public IncidentStatus Status { get; private set; }

    /// <summary>The name of the user who takes care of it, or null for nobody.</summary>
    public string? Assignee { get; private set; }

    public string? SourceIp { get; private set; }

    /// <summary>The machines on which something happened, in the order in which it did.</summary>
    public IReadOnlyList<string> Hosts { get; private set; } = [];

    /// <summary>The machines on which more than an attempt was seen.</summary>
    public IReadOnlyList<string> ReachedHosts { get; private set; } = [];

    /// <summary>The machines, short enough for a table.</summary>
    public string HostText =>
        string.Join(", ", Hosts.Take(NamedHosts)) + (Hosts.Count > NamedHosts ? $" +{Hosts.Count - NamedHosts}" : string.Empty);

    /// <summary>What its alerts have in common with each other or with later ones.</summary>
    public IReadOnlyList<string> Links { get; private set; } = [];

    /// <summary>Whether new events made a resolved incident current again.</summary>
    public bool IsReopened { get; private set; }

    /// <summary>Whether new events show that one more machine was reached.</summary>
    public bool HasSpread { get; private set; }

    public Severity Severity { get; private set; }

    public AttackStage Stage { get; private set; }

    public AttackOutcome Outcome { get; private set; }

    public DateTimeOffset FirstSeenAtUtc { get; private set; }

    public DateTimeOffset LastSeenAtUtc { get; private set; }

    public static Incident Open(long id, Alert alert)
    {
        var incident = new Incident
        {
            Id = id,
            Status = IncidentStatus.New,
            FirstSeenAtUtc = alert.FirstEventAtUtc,
            LastSeenAtUtc = alert.LastEventAtUtc,
        };

        incident.Include(alert);
        incident.HasSpread = false;
        return incident;
    }

    /// <summary>Starts over with the alerts that are left after others were taken away.</summary>
    public void Recalculate(IReadOnlyCollection<Alert> alerts)
    {
        var status = Status;
        (Severity, Stage, Outcome, SourceIp, Links, Hosts, ReachedHosts) = (default, default, default, null, [], [], []);
        (FirstSeenAtUtc, LastSeenAtUtc) = (DateTimeOffset.MaxValue, DateTimeOffset.MinValue);

        foreach (var alert in alerts)
        {
            Include(alert);
        }

        // Nothing new happened.
        (Status, IsReopened, HasSpread) = (status, false, false);
    }

    /// <summary>Adds an alert, or takes over what changed in one that already belongs here.</summary>
    public void Include(Alert alert)
    {
        alert.IncidentId = Id;
        SourceIp ??= alert.SourceIp;
        Links = [.. Links.Union(alert.Links).Take(MaxLinks)];
        Hosts = [.. Hosts.Union([alert.Host]).Take(MaxHosts)];

        if (IsMoreThanAttempt(alert) && !ReachedHosts.Contains(alert.Host) && ReachedHosts.Count < MaxHosts)
        {
            ReachedHosts = [.. ReachedHosts, alert.Host];
            HasSpread = true;
        }

        Severity = Max(Severity, alert.Severity);
        Stage = Max(Stage, alert.Stage);
        Outcome = Max(Outcome, alert.Outcome);
        FirstSeenAtUtc = alert.FirstEventAtUtc < FirstSeenAtUtc ? alert.FirstEventAtUtc : FirstSeenAtUtc;
        LastSeenAtUtc = alert.LastEventAtUtc > LastSeenAtUtc ? alert.LastEventAtUtc : LastSeenAtUtc;

        // Otherwise an attack that never pauses would stay hidden after somebody resolved it.
        if (Status == IncidentStatus.Resolved)
        {
            Status = IncidentStatus.New;
            IsReopened = true;
        }
    }

    private static bool IsMoreThanAttempt(Alert alert) =>
        alert.Stage >= AttackStage.Access || alert.Outcome >= AttackOutcome.LikelySucceeded;

    private static T Max<T>(T left, T right) where T : struct, Enum =>
        Comparer<T>.Default.Compare(left, right) >= 0 ? left : right;
}

public enum IncidentStatus
{
    New = 0,
    Investigating = 1,
    Resolved = 2,
    FalsePositive = 3,
}
