using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class RulesCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint) => new("rules", Text.RulesDescription)
    {
        CreateList(endpoint),
        CreateSwitch(endpoint, "enable", Text.RuleEnableDescription, isEnabled: true),
        CreateSwitch(endpoint, "disable", Text.RuleDisableDescription, isEnabled: false),
        CreateThreshold(endpoint),
        RuleExceptionCommand.Create(endpoint),
        CreateValidate(endpoint),
    };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.RulesListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListRulesAsync(new ListRulesRequest { Language = Caller.Language }, options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateSwitch(IpcEndpoint endpoint, string name, string description, bool isEnabled)
    {
        var id = new Argument<string>("id") { Description = Text.RuleIdDescription };
        var command = new Command(name, description) { id };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.SetRuleEnabledAsync(
                new SetRuleEnabledRequest
                {
                    SystemUser = Caller.SystemUser,
                    Id = result.GetRequiredValue(id),
                    IsEnabled = isEnabled,
                },
                options),
            Describe,
            cancellationToken,
            notFound: Text.RuleNotFound(result.GetRequiredValue(id))));

        return command;
    }

    private static Command CreateThreshold(IpcEndpoint endpoint)
    {
        var id = new Argument<string>("id") { Description = Text.RuleIdDescription };
        var count = new Option<int?>("--count") { Description = Text.RuleCountDescription };
        var minutes = new Option<int?>("--minutes") { Description = Text.RuleMinutesDescription };
        var reset = new Option<bool>("--reset") { Description = Text.RuleResetDescription };
        var command = new Command("threshold", Text.RuleThresholdDescription) { id, count, minutes, reset };

        command.Validators.Add(result =>
        {
            var isComplete = result.GetValue(count) is not null && result.GetValue(minutes) is not null;
            var isEmpty = result.GetValue(count) is null && result.GetValue(minutes) is null;

            if (result.GetValue(reset) ? !isEmpty : !isComplete)
            {
                result.AddError(Text.RuleThresholdUsage);
            }
        });

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.SetRuleThresholdAsync(
                new SetRuleThresholdRequest
                {
                    SystemUser = Caller.SystemUser,
                    Id = result.GetRequiredValue(id),
                    Threshold = result.GetValue(reset) ? null : new RuleThreshold
                    {
                        Count = result.GetValue(count)!.Value,
                        Minutes = result.GetValue(minutes)!.Value,
                    },
                },
                options),
            Describe,
            cancellationToken,
            notFound: Text.RuleNotFound(result.GetRequiredValue(id))));

        return command;
    }

    private static Command CreateValidate(IpcEndpoint endpoint)
    {
        var file = new Argument<string>("file") { Description = Text.RuleFileDescription };
        var command = new Command("validate", Text.RuleValidateDescription) { file };

        command.SetAction((result, cancellationToken) =>
        {
            var path = result.GetRequiredValue(file);

            return ServerCall.RunAsync(
                endpoint,
                result,
                async (client, options) => await client.ValidateRuleAsync(
                    new ValidateRuleRequest { Content = Read(path) }, options),
                reply => reply.Problem.Length == 0
                    ? Text.RuleValid
                    : throw new RefusedException(ExitCode.InvalidValue, reply.Problem),
                cancellationToken);
        });

        return command;
    }

    private static string Read(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.CannotReadFile(path));
        }
    }

    /// <summary>Says that a change was saved, or refuses it.</summary>
    internal static string Describe(RuleChangeReply reply) => reply.Error == RuleError.None
        ? Text.Saved
        : throw new RefusedException(ExitCode.InvalidValue, reply.Error switch
        {
            RuleError.NoThreshold => Text.RuleHasNoThreshold,
            RuleError.InvalidThreshold => Text.InvalidThreshold,
            RuleError.NothingExcepted => Text.NothingExcepted,
            RuleError.InvalidSource => Text.InvalidExceptionSource,
            RuleError.InvalidTarget => Text.InvalidExceptionTarget,
            RuleError.NoReason => Text.NoExceptionReason,
            RuleError.AlreadyExpired => Text.ExceptionAlreadyExpired,
            RuleError.TooManyExceptions => Text.TooManyExceptions,
            _ => Text.ServerError,
        });

    private static string Describe(ListRulesReply reply) => Layout.Table([
        [Text.Rule, Text.State, Text.Severity, Text.Threshold, Text.Exceptions, string.Empty],
        .. reply.Rules.Select(rule => new[]
        {
            rule.Id,
            rule.IsEnabled ? Text.Enabled : Text.Disabled,
            IncidentText.Describe(rule.Severity),
            Describe(rule),
            rule.Exceptions == 0 ? "-" : $"{rule.Exceptions}",
            rule.Title,
        }),
    ]);

    /// <summary>Marks a threshold that somebody changed.</summary>
    private static string Describe(Rule rule) => rule.Threshold is not { } threshold
        ? "-"
        : $"{Text.RuleThreshold(threshold.Count, threshold.Minutes)}{(threshold.Equals(rule.OriginalThreshold) ? "" : " *")}";

    private static string ToJson(ListRulesReply reply) => Json.Write(new
    {
        SchemaVersion,
        Rules = reply.Rules.Select(rule => new
        {
            rule.Id,
            rule.Title,
            Severity = Json.Name(rule.Severity),
            rule.IsEnabled,
            Threshold = ToPart(rule.Threshold),
            OriginalThreshold = ToPart(rule.OriginalThreshold),
            rule.Exceptions,
        }),
    });

    private static object? ToPart(RuleThreshold? threshold) =>
        threshold is null ? null : new { threshold.Count, threshold.Minutes };
}
