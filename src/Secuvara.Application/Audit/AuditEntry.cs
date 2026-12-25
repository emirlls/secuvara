using Secuvara.Application.Access;

namespace Secuvara.Application.Audit;

/// <summary>Something a person did. Never contains secrets.</summary>
public sealed record AuditEntry
{
    public long Id { get; init; }

    public required DateTimeOffset AtUtc { get; init; }

    public required string Actor { get; init; }

    public required string Action { get; init; }

    public string? Target { get; init; }

    public string? Before { get; init; }

    public string? After { get; init; }

    public static AuditEntry Create(
        DateTimeOffset now, Actor actor, string action, string? target = null, string? before = null, string? after = null) =>
        new() { AtUtc = now, Actor = actor.Name, Action = action, Target = target, Before = before, After = after };
}

public static class AuditActions
{
    public const string SignedIn = "session.signedIn";
    public const string SignInFailed = "session.failed";
    public const string SetupCodeCreated = "setupCode.created";
    public const string UserCreated = "user.created";
    public const string UserRoleChanged = "user.roleChanged";
    public const string UserEnabledChanged = "user.enabledChanged";
    public const string UserPasswordChanged = "user.passwordChanged";
    public const string UserMfaEnabled = "user.mfaEnabled";
    public const string UserMfaReset = "user.mfaReset";
    public const string SettingChanged = "setting.changed";
    public const string RuleEnabledChanged = "rule.enabledChanged";
    public const string RuleThresholdChanged = "rule.thresholdChanged";
    public const string RuleExceptionAdded = "rule.exceptionAdded";
    public const string RuleExceptionRemoved = "rule.exceptionRemoved";
    public const string GatewayApproved = "gateway.approved";
    public const string GatewayRevoked = "gateway.revoked";
    public const string RecipientSaved = "recipient.saved";
    public const string RecipientRemoved = "recipient.removed";
    public const string WebhookSaved = "webhook.saved";
    public const string WebhookRemoved = "webhook.removed";
    public const string ThreatListSaved = "threatList.saved";
    public const string ThreatListRemoved = "threatList.removed";
    public const string AddressBlocked = "address.blocked";
    public const string AddressUnblocked = "address.unblocked";
    public const string MailPasswordChanged = "mailPassword.changed";
    public const string MailPasswordRemoved = "mailPassword.removed";
    public const string ReportExported = "report.exported";
    public const string IncidentSeparated = "incident.separated";
    public const string PentestSaved = "pentest.saved";
    public const string PentestRemoved = "pentest.removed";
    public const string PentestActionsAdded = "pentest.actionsAdded";
    public const string PentestActionRemoved = "pentest.actionRemoved";
    public const string SelfTestStarted = "selfTest.started";
    public const string SensorJoined = "sensor.joined";
    public const string SensorRevoked = "sensor.revoked";
    public const string BackupCreated = "backup.created";
    public const string BackupRestored = "backup.restored";
}
