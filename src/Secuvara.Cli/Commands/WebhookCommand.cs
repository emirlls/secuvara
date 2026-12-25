using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>Chats and programs that hear about incidents at once.</summary>
internal static class WebhookCommand
{
    private const int SchemaVersion = 1;

    // The server gives up on the other side after 15 seconds.
    private static readonly TimeSpan s_testTimeout = TimeSpan.FromSeconds(30);

    public static Command Create(IpcEndpoint endpoint, Func<string, string> readSecret) =>
        new("webhook", Text.WebhookDescription)
        {
            CreateList(endpoint),
            CreateSet(endpoint, readSecret),
            CreateRemove(endpoint),
            CreateTest(endpoint),
        };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.WebhookListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListWebhooksAsync(new ListWebhooksRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateSet(IpcEndpoint endpoint, Func<string, string> readSecret)
    {
        var name = new Argument<string>("name") { Description = Text.WebhookNameDescription };
        var kind = Choice("--kind", Text.WebhookKindDescription, "slack", "teams", "discord", "generic");
        var language = LanguageOption.Create();
        var immediate = Choice("--immediate", Text.WebhookImmediateDescription, "low", "medium", "high", "critical");
        var detail = Choice("--detail", Text.RecipientDetailDescription, "summary", "technical");
        var newAddress = new Option<bool>("--new-address") { Description = Text.WebhookNewAddressDescription };
        var command = new Command("set", Text.WebhookSetDescription) { name, kind, language, immediate, detail, newAddress };

        command.SetAction(async (result, cancellationToken) =>
        {
            var wanted = result.GetRequiredValue(name).Trim();
            Webhook? existing;

            try
            {
                var reply = await ServerCall.AskAsync(
                    endpoint,
                    async (client, options) => await client.ListWebhooksAsync(new ListWebhooksRequest(), options),
                    cancellationToken);
                existing = reply.Webhooks.FirstOrDefault(
                    webhook => string.Equals(webhook.Name, wanted, StringComparison.OrdinalIgnoreCase));
            }
            catch (RefusedException exception)
            {
                await result.InvocationConfiguration.Error.WriteLineAsync(exception.Message);
                return exception.ExitCode;
            }

            var webhook = existing ?? new Webhook
            {
                Name = wanted,
                Language = LanguageOption.Default,
                ImmediateFrom = Severity.High,
                Detail = DetailLevel.Technical,
            };
            webhook.Kind = Parse(result.GetValue(kind), webhook.Kind);
            webhook.Language = result.GetValue(language) ?? webhook.Language;
            webhook.ImmediateFrom = Parse(result.GetValue(immediate), webhook.ImmediateFrom);
            webhook.Detail = Parse(result.GetValue(detail), webhook.Detail);

            if (webhook.Kind == WebhookKind.Unspecified)
            {
                await result.InvocationConfiguration.Error.WriteLineAsync(Text.WebhookKindMissing);
                return ExitCode.InvalidUsage;
            }

            var address = string.Empty;

            if (existing is null || result.GetValue(newAddress))
            {
                address = readSecret(Text.WebhookAddressPrompt);

                // To the server, no address means that the stored one stays.
                if (string.IsNullOrWhiteSpace(address))
                {
                    await result.InvocationConfiguration.Error.WriteLineAsync(Text.WebhookInvalidAddress);
                    return ExitCode.InvalidValue;
                }
            }

            return await ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.SaveWebhookAsync(
                    new SaveWebhookRequest { SystemUser = Caller.SystemUser, Webhook = webhook, Address = address }, options),
                Describe,
                cancellationToken);
        });

        return command;
    }

    private static Command CreateRemove(IpcEndpoint endpoint)
    {
        var name = new Argument<string>("name") { Description = Text.WebhookNameDescription };
        var command = new Command("remove", Text.WebhookRemoveDescription) { name };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.RemoveWebhookAsync(
                new RemoveWebhookRequest { SystemUser = Caller.SystemUser, Name = result.GetRequiredValue(name) }, options),
            _ => Text.WebhookRemoved,
            cancellationToken,
            notFound: Text.WebhookNotFound(result.GetRequiredValue(name))));

        return command;
    }

    private static Command CreateTest(IpcEndpoint endpoint)
    {
        var name = new Argument<string>("name") { Description = Text.WebhookNameDescription };
        var command = new Command("test", Text.WebhookTestDescription) { name };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.SendTestWebhookAsync(
                new SendTestWebhookRequest { Name = result.GetRequiredValue(name) }, options),
            reply => reply.Failure is null
                ? Text.WebhookTestSent
                : throw new RefusedException(ExitCode.MailNotSent, Describe(reply.Failure)),
            cancellationToken,
            notFound: Text.WebhookNotFound(result.GetRequiredValue(name)),
            timeout: s_testTimeout));

        return command;
    }

    private static string Describe(SaveWebhookReply reply) => reply.Result == SaveWebhookResult.Saved
        ? Text.Saved
        : throw new RefusedException(ExitCode.InvalidValue, reply.Result switch
        {
            SaveWebhookResult.InvalidName => Text.WebhookInvalidName,
            SaveWebhookResult.InvalidAddress => Text.WebhookInvalidAddress,
            SaveWebhookResult.TooMany => Text.WebhookTooMany,
            _ => Text.WebhookInvalid,
        });

    private static string Describe(ListWebhooksReply reply) => reply.Webhooks.Count == 0
        ? Text.NoWebhooks
        : Layout.Table([
            [Text.RecipientName, Text.WebhookKind, Text.Address, Text.LanguageTitle, Text.Immediate, Text.Detail, Text.WebhookLastSent],
            .. reply.Webhooks.Select(webhook => new[]
            {
                webhook.Name,
                Describe(webhook.Kind),
                webhook.Host,
                webhook.Language,
                IncidentText.Describe(webhook.ImmediateFrom),
                webhook.Detail == DetailLevel.Summary ? Text.DetailSummary : Text.DetailTechnical,
                webhook.Failure is { } failure ? Describe(failure)
                    : webhook.LastSentAt is { } sentAt ? LocalTime.Format(sentAt)
                    : Text.Never,
            }),
        ]);

    private static string Describe(WebhookKind kind) => kind switch
    {
        WebhookKind.Slack => "Slack",
        WebhookKind.Teams => "Microsoft Teams",
        WebhookKind.Discord => "Discord",
        WebhookKind.Generic => "JSON",
        _ => Text.Unknown,
    };

    private static string Describe(WebhookFailure failure)
    {
        var reason = failure.Code switch
        {
            WebhookFailureCode.AddressMissing => Text.WebhookFailureAddressMissing,
            WebhookFailureCode.Unreachable => Text.WebhookFailureUnreachable,
            WebhookFailureCode.CertificateRefused => Text.WebhookFailureCertificateRefused,
            WebhookFailureCode.Refused => Text.WebhookFailureRefused,
            WebhookFailureCode.Demo => Text.WebhookFailureDemo,
            _ => Text.Unknown,
        };

        return failure.Detail.Length == 0 ? reason : $"{reason} ({failure.Detail})";
    }

    private static Option<string> Choice(string name, string description, params string[] allowed)
    {
        var option = new Option<string>(name) { Description = description };
        option.AcceptOnlyFromAmong(allowed);
        return option;
    }

    private static T Parse<T>(string? value, T current) where T : struct, Enum =>
        value is null ? current : Enum.Parse<T>(value, ignoreCase: true);

    private static string ToJson(ListWebhooksReply reply) => Json.Write(new
    {
        SchemaVersion,
        Webhooks = reply.Webhooks.Select(webhook => new
        {
            webhook.Name,
            Kind = Json.Name(webhook.Kind),
            webhook.Host,
            webhook.Language,
            ImmediateFrom = Json.Name(webhook.ImmediateFrom),
            Detail = Json.Name(webhook.Detail),
            LastSentAt = webhook.LastSentAt?.ToDateTimeOffset(),
            Failure = webhook.Failure is { } failure ? Json.Name(failure.Code) : null,
            FailureDetail = webhook.Failure is { Detail.Length: > 0 } ? webhook.Failure.Detail : null,
        }),
    });
}
