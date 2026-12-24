using System.CommandLine;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class RuleExceptionCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint) => new("exception", Text.ExceptionDescription)
    {
        CreateList(endpoint),
        CreateAdd(endpoint),
        CreateRemove(endpoint),
    };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.ExceptionListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListRuleExceptionsAsync(new ListRuleExceptionsRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateAdd(IpcEndpoint endpoint)
    {
        var rule = new Argument<string>("rule") { Description = Text.RuleIdDescription };
        var source = new Option<string?>("--source") { Description = Text.ExceptionSourceDescription };
        var user = new Option<string?>("--user") { Description = Text.ExceptionUserDescription };
        var target = new Option<string?>("--target") { Description = Text.ExceptionTargetDescription };
        var reason = new Option<string>("--reason") { Description = Text.ExceptionReasonDescription, Required = true };
        var until = TimeOption.Create("--until", Text.ExceptionUntilDescription, isRequired: false);
        var command = new Command("add", Text.ExceptionAddDescription) { rule, source, user, target, reason, until };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) =>
            {
                var exception = new RuleException
                {
                    RuleId = result.GetRequiredValue(rule),
                    Reason = result.GetRequiredValue(reason),
                    ExpiresAt = result.GetValue(until)?.ToTimestamp(),
                };

                if (result.GetValue(source) is { } network)
                {
                    exception.Source = network;
                }

                if (result.GetValue(user) is { } account)
                {
                    exception.User = account;
                }

                if (result.GetValue(target) is { } path)
                {
                    exception.Target = path;
                }

                return client.AddRuleExceptionAsync(
                    new AddRuleExceptionRequest { SystemUser = Caller.SystemUser, Exception = exception }, options);
            },
            RulesCommand.Describe,
            cancellationToken,
            notFound: Text.RuleNotFound(result.GetRequiredValue(rule))));

        return command;
    }

    private static Command CreateRemove(IpcEndpoint endpoint)
    {
        var id = new Argument<int>("id") { Description = Text.ExceptionIdDescription };
        var command = new Command("remove", Text.ExceptionRemoveDescription) { id };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.RemoveRuleExceptionAsync(
                new RemoveRuleExceptionRequest { SystemUser = Caller.SystemUser, Id = result.GetValue(id) }, options),
            RulesCommand.Describe,
            cancellationToken,
            notFound: Text.ExceptionNotFound(result.GetValue(id))));

        return command;
    }

    private static string Describe(ListRuleExceptionsReply reply) => reply.Exceptions.Count == 0
        ? Text.NoExceptions
        : Layout.Table([
            [Text.IncidentId, Text.Rule, Text.Exception, Text.ExceptionEnd, Text.ExceptionBy, Text.ExceptionReason],
            .. reply.Exceptions.Select(exception => new[]
            {
                $"{exception.Id}",
                exception.RuleId,
                string.Join(" + ", new[] { exception.Source, exception.User, exception.Target }.Where(part => part.Length > 0)),
                exception.ExpiresAt is null ? "-"
                    : exception.IsActive ? LocalTime.Format(exception.ExpiresAt)
                    : Text.ExceptionExpired,
                exception.CreatedBy,
                exception.Reason,
            }),
        ]);

    private static string ToJson(ListRuleExceptionsReply reply) => Json.Write(new
    {
        SchemaVersion,
        Exceptions = reply.Exceptions.Select(exception => new
        {
            exception.Id,
            exception.RuleId,
            Source = exception.HasSource ? exception.Source : null,
            User = exception.HasUser ? exception.User : null,
            Target = exception.HasTarget ? exception.Target : null,
            exception.Reason,
            exception.CreatedBy,
            CreatedAtUtc = exception.CreatedAt.ToDateTimeOffset(),
            ExpiresAtUtc = exception.ExpiresAt?.ToDateTimeOffset(),
            exception.IsActive,
        }),
    });
}
