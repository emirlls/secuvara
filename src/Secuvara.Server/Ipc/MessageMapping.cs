using System.Diagnostics;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Sensors;
using Secuvara.Server.Sensors;
using App = Secuvara.Application;
using Domain = Secuvara.Domain;
using V1 = Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

/// <summary>Translates between the messages of the contract and the model of the server.</summary>
internal static class MessageMapping
{
    public static SourceHealth ToSourceHealth(V1.SourceStatus source) => new(source.Name, source.State switch
    {
        V1.SourceState.Starting => SourceState.Starting,
        V1.SourceState.Working => SourceState.Working,
        V1.SourceState.PermissionDenied => SourceState.PermissionDenied,
        V1.SourceState.NotFound => SourceState.NotFound,
        V1.SourceState.NotConfigured => SourceState.NotConfigured,
        V1.SourceState.TurnedOff => SourceState.TurnedOff,
        _ => SourceState.Failed,
    });

    public static V1.SensorStatus ToMessage(App.Sensors.SensorStatus status)
    {
        var message = new V1.SensorStatus
        {
            Connection = status.State switch
            {
                SensorState.NeverConnected => V1.SensorConnection.NeverConnected,
                SensorState.Connected => V1.SensorConnection.Connected,
                SensorState.Lost => V1.SensorConnection.Lost,
                _ => throw new UnreachableException(),
            },
            LastSeenAt = status.LastSeenAtUtc?.ToTimestamp(),
            Sources = { status.Sources.Select(ToMessage) },
        };

        if (status.IsClockWrong)
        {
            message.ClockDifference = status.ClockDifference.ToDuration();
        }

        if (status.Version is not null)
        {
            message.Version = status.Version.ToString();
        }

        return message;
    }

    public static V1.CreateJoinCodeReply ToMessage(JoinCodeResult result, int port) => new()
    {
        Error = result.Error switch
        {
            JoinCodeError.None => V1.JoinCodeError.None,
            JoinCodeError.NotListening => V1.JoinCodeError.NotListening,
            JoinCodeError.InvalidName => V1.JoinCodeError.InvalidName,
            JoinCodeError.NameTaken => V1.JoinCodeError.NameTaken,
            _ => throw new UnreachableException(),
        },
        Code = result.Code ?? string.Empty,
        ValidFor = App.Sensors.SensorInvitations.Lifetime.ToDuration(),
        Port = port,
    };

    public static V1.NetworkDevice ToMessage(App.Network.DeviceStatus status, App.Sensors.SensorDirectory sensors)
    {
        var message = new V1.NetworkDevice
        {
            Interface = status.Device.Interface,
            Address = status.Device.Address,
            Mac = status.Device.Mac,
            LastSeenAt = status.Device.LastSeenAtUtc.ToTimestamp(),
            Host = sensors.FindName(status.Device.SensorId) ?? string.Empty,
        };

        if (status.State is { } state)
        {
            message.Gateway = state switch
            {
                Domain.Network.GatewayState.AwaitingApproval => V1.GatewayState.AwaitingApproval,
                Domain.Network.GatewayState.Approved => V1.GatewayState.Approved,
                Domain.Network.GatewayState.Unexpected => V1.GatewayState.Unexpected,
                _ => throw new UnreachableException(),
            };
        }

        return message;
    }

    public static V1.Incident ToMessage(
        Domain.Incidents.Incident incident, string title, Domain.Testing.Pentest? pentest)
    {
        var message = new V1.Incident
        {
            Id = incident.Id,
            Title = title,
            Severity = ToMessage(incident.Severity),
            Outcome = incident.Outcome switch
            {
                Domain.Detection.AttackOutcome.Unknown => V1.Outcome.Unknown,
                Domain.Detection.AttackOutcome.Attempted => V1.Outcome.Attempted,
                Domain.Detection.AttackOutcome.LikelySucceeded => V1.Outcome.LikelySucceeded,
                Domain.Detection.AttackOutcome.Confirmed => V1.Outcome.Confirmed,
                _ => throw new UnreachableException(),
            },
            Host = incident.HostText,
            Hosts = { incident.Hosts },
            FirstSeenAt = incident.FirstSeenAtUtc.ToTimestamp(),
            LastSeenAt = incident.LastSeenAtUtc.ToTimestamp(),
        };

        if (incident.SourceIp is not null)
        {
            message.SourceIp = incident.SourceIp;
        }

        if (pentest is not null)
        {
            message.Pentest = pentest.Name;
        }

        return message;
    }

    public static V1.IncidentDetails ToMessage(
        App.Incidents.IncidentDetails details, RuleCatalog rules, string language)
    {
        var events = details.Evidence.ToDictionary(e => e.Id);
        var mostSerious = details.Alerts.MaxBy(alert => alert.Severity)!;

        return new V1.IncidentDetails
        {
            Incident = ToMessage(details.Incident, rules.Describe(mostSerious.RuleId, language).Title, details.Pentest),
            Alerts = { details.Alerts.Select(alert => ToMessage(alert, events, rules, language)) },
            Related =
            {
                details.Related.Select(summary =>
                    ToMessage(summary.Incident, rules.Describe(summary.RuleIds[0], language).Title, summary.Pentest)),
            },
        };
    }

    private static V1.Alert ToMessage(
        Domain.Detection.Alert alert, Dictionary<Guid, SecurityEvent> events, RuleCatalog rules, string language)
    {
        var text = rules.Describe(alert.RuleId, language);

        return new V1.Alert
        {
            RuleId = alert.RuleId,
            Title = text.Title,
            Description = text.Description,
            Advice = { text.Advice },
            MitreTechniques = { rules.MitreTechniques(alert.RuleId) },
            Severity = ToMessage(alert.Severity),
            Confidence = alert.Confidence switch
            {
                Domain.Detection.Confidence.Low => V1.Confidence.Low,
                Domain.Detection.Confidence.Medium => V1.Confidence.Medium,
                Domain.Detection.Confidence.High => V1.Confidence.High,
                _ => throw new UnreachableException(),
            },
            Stage = alert.Stage switch
            {
                Domain.Detection.AttackStage.None => V1.Stage.None,
                Domain.Detection.AttackStage.Reconnaissance => V1.Stage.Reconnaissance,
                Domain.Detection.AttackStage.AccessAttempt => V1.Stage.AccessAttempt,
                Domain.Detection.AttackStage.Access => V1.Stage.Access,
                Domain.Detection.AttackStage.Persistence => V1.Stage.Persistence,
                Domain.Detection.AttackStage.Impact => V1.Stage.Impact,
                _ => throw new UnreachableException(),
            },
            Host = alert.Host,
            EventCount = alert.EventCount,
            FirstEventAt = alert.FirstEventAtUtc.ToTimestamp(),
            LastEventAt = alert.LastEventAtUtc.ToTimestamp(),
            Evidence = { alert.EvidenceIds.Where(events.ContainsKey).Select(id => ToMessage(events[id])) },
        };
    }

    private static V1.Evidence ToMessage(SecurityEvent securityEvent)
    {
        var message = new V1.Evidence
        {
            OccurredAt = securityEvent.OccurredAtUtc.ToTimestamp(),
            Source = securityEvent.Source,
            SourceRef = securityEvent.SourceRef,
        };

        if (securityEvent.User is not null)
        {
            message.User = securityEvent.User;
        }

        if (securityEvent.Excerpt is not null)
        {
            message.Excerpt = securityEvent.Excerpt;
        }

        return message;
    }

    private static V1.SourceStatus ToMessage(SourceHealth source) => new()
    {
        Name = source.Name,
        State = source.State switch
        {
            SourceState.Starting => V1.SourceState.Starting,
            SourceState.Working => V1.SourceState.Working,
            SourceState.PermissionDenied => V1.SourceState.PermissionDenied,
            SourceState.NotFound => V1.SourceState.NotFound,
            SourceState.Failed => V1.SourceState.Failed,
            SourceState.NotConfigured => V1.SourceState.NotConfigured,
            SourceState.TurnedOff => V1.SourceState.TurnedOff,
            _ => throw new UnreachableException(),
        },
    };

    public static UserRole ToRole(V1.Role role) => role switch
    {
        V1.Role.Viewer => UserRole.Viewer,
        V1.Role.Analyst => UserRole.Analyst,
        V1.Role.Administrator => UserRole.Administrator,
        _ => throw new RpcException(new Status(StatusCode.InvalidArgument, "The role is missing.")),
    };

    public static V1.Role ToMessage(UserRole role) => role switch
    {
        UserRole.Viewer => V1.Role.Viewer,
        UserRole.Analyst => V1.Role.Analyst,
        UserRole.Administrator => V1.Role.Administrator,
        _ => throw new UnreachableException(),
    };

    public static V1.Severity ToMessage(Domain.Detection.Severity severity) => severity switch
    {
        Domain.Detection.Severity.Low => V1.Severity.Low,
        Domain.Detection.Severity.Medium => V1.Severity.Medium,
        Domain.Detection.Severity.High => V1.Severity.High,
        Domain.Detection.Severity.Critical => V1.Severity.Critical,
        _ => throw new UnreachableException(),
    };
}
