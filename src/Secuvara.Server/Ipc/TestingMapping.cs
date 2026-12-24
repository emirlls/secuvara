using System.Diagnostics;
using System.Text.Json;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Documents;
using App = Secuvara.Application.Testing;
using Model = Secuvara.Domain.Testing;
using V1 = Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

/// <summary>Translates penetration tests and self-tests between the contract and the model of the server.</summary>
internal static class TestingMapping
{
    public static V1.Pentest ToMessage(Model.Pentest pentest) => new()
    {
        Id = pentest.Id,
        Name = pentest.Name,
        StartsAt = pentest.StartsAtUtc.ToTimestamp(),
        EndsAt = pentest.EndsAtUtc.ToTimestamp(),
        Sources = { pentest.Sources },
        AuthorizedBy = pentest.AuthorizedBy,
    };

    public static App.PentestValues ToValues(V1.Pentest pentest) => new(
        pentest.Name, pentest.StartsAt.ToDateTimeOffset(), pentest.EndsAt.ToDateTimeOffset(), pentest.Sources);

    public static V1.PentestError ToMessage(App.PentestError error) => error switch
    {
        App.PentestError.None => V1.PentestError.None,
        App.PentestError.Invalid => V1.PentestError.InvalidName,
        App.PentestError.InvalidPeriod => V1.PentestError.InvalidPeriod,
        App.PentestError.InvalidSources => V1.PentestError.InvalidSources,
        App.PentestError.InvalidAction => V1.PentestError.InvalidAction,
        App.PentestError.TooMany or App.PentestError.TooManyActions => V1.PentestError.TooMany,
        _ => throw new UnreachableException(),
    };

    public static V1.ImportPentestActionsReply ToMessage(App.ActionImport import)
    {
        var message = new V1.ImportPentestActionsReply { Error = ToMessage(import.Error), Added = import.Added };

        if (import.InvalidLine is { } line)
        {
            message.InvalidLine = line;
        }

        if (import.InvalidAction is { } action)
        {
            message.InvalidAction = SensorEventReader.Clean(action.Description);
        }

        return message;
    }

    public static V1.PentestDetails ToMessage(App.PentestResult result, Document report) => new()
    {
        Pentest = ToMessage(result.Pentest),
        Actions = { result.Actions.Select(ToMessage) },
        Text = TextFormat.Write(report),
        Html = HtmlFormat.Write(report),
    };

    public static V1.SelfTest ToMessage(App.SelfTestStatus test) => new()
    {
        Id = test.Id,
        Mark = test.Mark,
        StartedAt = test.StartedAtUtc.ToTimestamp(),
        Checks = { test.Checks.Select(ToMessage) },
    };

    public static Dictionary<Model.SelfTestKind, Model.TraceState> ToTraces(IEnumerable<V1.SelfTestTrace> traces) =>
        traces.DistinctBy(trace => trace.Kind).ToDictionary(
            trace => trace.Kind switch
            {
                V1.SelfTestKind.Login => Model.SelfTestKind.Login,
                V1.SelfTestKind.Website => Model.SelfTestKind.Website,
                _ => throw new RpcException(new Status(StatusCode.InvalidArgument, "The trace is not known.")),
            },
            trace => trace.State switch
            {
                V1.TraceState.Left => Model.TraceState.Left,
                V1.TraceState.NothingToTest => Model.TraceState.NothingToTest,
                _ => Model.TraceState.Failed,
            });

    private static V1.PentestAction ToMessage(App.JudgedAction judged)
    {
        var message = new V1.PentestAction
        {
            StartedAt = judged.Action.StartedAtUtc.ToTimestamp(),
            EndedAt = judged.Action.EndedAtUtc.ToTimestamp(),
            Kind = Name(judged.Action.Kind),
            Description = judged.Action.Description,
            Outcome = Name(judged.Outcome),
            IncidentIds = { judged.Alerts.Select(alert => alert.IncidentId).Distinct() },
            RuleIds = { judged.Alerts.Select(alert => alert.RuleId).Distinct() },
        };

        if (judged.Reason is { } reason)
        {
            message.Reason = Name(reason);
        }

        return message;
    }

    private static V1.SelfTestCheck ToMessage(App.CheckStatus check)
    {
        var message = new V1.SelfTestCheck
        {
            Kind = check.Kind switch
            {
                Model.SelfTestKind.Login => V1.SelfTestKind.Login,
                Model.SelfTestKind.Website => V1.SelfTestKind.Website,
                _ => throw new UnreachableException(),
            },
            Outcome = check.Outcome switch
            {
                Model.SelfTestOutcome.Waiting => V1.SelfTestOutcome.Waiting,
                Model.SelfTestOutcome.Noticed => V1.SelfTestOutcome.Noticed,
                Model.SelfTestOutcome.Missed => V1.SelfTestOutcome.Missed,
                Model.SelfTestOutcome.NothingToTest => V1.SelfTestOutcome.NothingToTest,
                Model.SelfTestOutcome.Failed => V1.SelfTestOutcome.Failed,
                _ => throw new UnreachableException(),
            },
            RuleIds = { check.RuleIds },
            NoticedAt = check.NoticedAtUtc?.ToTimestamp(),
        };

        if (check.Source is not null)
        {
            message.Source = check.Source;
        }

        return message;
    }

    // The same names as in the API of the panel.
    private static string Name<T>(T value) where T : struct, System.Enum =>
        JsonNamingPolicy.CamelCase.ConvertName($"{value}");
}
