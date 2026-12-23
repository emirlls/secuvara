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
            _ => Text.Saved,
            cancellationToken,
            notFound: Text.RuleNotFound(result.GetRequiredValue(id))));

        return command;
    }

    private static string Describe(ListRulesReply reply) => Layout.Table([
        [Text.Rule, Text.State, Text.Severity, string.Empty],
        .. reply.Rules.Select(rule => new[]
        {
            rule.Id,
            rule.IsEnabled ? Text.Enabled : Text.Disabled,
            IncidentText.Describe(rule.Severity),
            rule.Title,
        }),
    ]);

    private static string ToJson(ListRulesReply reply) => Json.Write(new
    {
        SchemaVersion,
        Rules = reply.Rules.Select(rule => new
        {
            rule.Id,
            rule.Title,
            Severity = Json.Name(rule.Severity),
            rule.IsEnabled,
        }),
    });
}
