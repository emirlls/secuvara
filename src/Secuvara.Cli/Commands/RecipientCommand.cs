using System.CommandLine;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class RecipientCommand
{
    private const int SchemaVersion = 1;
    private const string Never = "never";

    public static Command Create(IpcEndpoint endpoint) => new("recipient", Text.RecipientDescription)
    {
        CreateList(endpoint),
        CreateSet(endpoint),
        CreateRemove(endpoint),
    };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.RecipientListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.GetMailAsync(new GetMailRequest(), options),
            result.GetValue(json) ? ToJson : MailText.DescribeRecipients,
            cancellationToken));

        return command;
    }

    private static Command CreateSet(IpcEndpoint endpoint)
    {
        var address = new Argument<string>("address") { Description = Text.RecipientAddressDescription };
        var name = new Option<string>("--name") { Description = Text.RecipientNameDescription };
        var language = LanguageOption.Create();
        var immediate = Choice("--immediate", Text.RecipientImmediateDescription, Never, "low", "medium", "high", "critical");
        var digest = Choice("--digest", Text.RecipientDigestDescription, Never, "daily", "weekly");
        var detail = Choice("--detail", Text.RecipientDetailDescription, "summary", "technical");
        var command = new Command("set", Text.RecipientSetDescription) { address, name, language, immediate, digest, detail };

        command.SetAction((result, cancellationToken) =>
        {
            var wanted = result.GetRequiredValue(address);

            return ServerCall.RunAsync(
                endpoint,
                result,
                async (client, options) =>
                {
                    var recipient = await FindAsync(client, wanted, options) ?? CreateNew(wanted);
                    recipient.Name = result.GetValue(name) ?? recipient.Name;
                    recipient.Language = result.GetValue(language) ?? recipient.Language;
                    recipient.ImmediateFrom = result.GetValue(immediate) switch
                    {
                        null => recipient.ImmediateFrom,
                        Never => Severity.Unspecified,
                        var severity => Enum.Parse<Severity>(severity, ignoreCase: true),
                    };
                    recipient.Digest = Parse(result.GetValue(digest), recipient.Digest);
                    recipient.Detail = Parse(result.GetValue(detail), recipient.Detail);

                    return await client.SaveRecipientAsync(
                        new SaveRecipientRequest { SystemUser = Caller.SystemUser, Recipient = recipient }, options);
                },
                reply => reply.Result == SaveRecipientResult.Saved
                    ? Text.Saved
                    : throw new RefusedException(ExitCode.InvalidValue, reply.Result switch
                    {
                        SaveRecipientResult.InvalidAddress => Text.InvalidAddress(wanted),
                        SaveRecipientResult.TooMany => Text.TooManyRecipients,
                        _ => Text.InvalidRecipient,
                    }),
                cancellationToken);
        });

        return command;
    }

    private static Command CreateRemove(IpcEndpoint endpoint)
    {
        var address = new Argument<string>("address") { Description = Text.RecipientAddressDescription };
        var command = new Command("remove", Text.RecipientRemoveDescription) { address };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.RemoveRecipientAsync(
                new RemoveRecipientRequest { SystemUser = Caller.SystemUser, Address = result.GetRequiredValue(address) },
                options),
            _ => Text.RecipientRemoved,
            cancellationToken,
            notFound: Text.RecipientNotFound(result.GetRequiredValue(address))));

        return command;
    }

    private static async Task<Recipient?> FindAsync(
        Management.ManagementClient client, string address, CallOptions options) =>
        (await client.GetMailAsync(new GetMailRequest(), options)).Recipients
            .FirstOrDefault(recipient => string.Equals(recipient.Address, address.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Only what cannot wait at once, and everything else once a day.</summary>
    private static Recipient CreateNew(string address) => new()
    {
        Address = address,
        Language = LanguageOption.Default,
        ImmediateFrom = Severity.Critical,
        Digest = DigestFrequency.Daily,
        Detail = DetailLevel.Technical,
    };

    private static Option<string> Choice(string name, string description, params string[] allowed)
    {
        var option = new Option<string>(name) { Description = description };
        option.AcceptOnlyFromAmong(allowed);
        return option;
    }

    private static T Parse<T>(string? value, T current) where T : struct, Enum =>
        value is null ? current : Enum.Parse<T>(value, ignoreCase: true);

    private static string ToJson(GetMailReply reply) => Json.Write(new
    {
        SchemaVersion,
        Recipients = reply.Recipients.Select(recipient => new
        {
            recipient.Address,
            recipient.Name,
            recipient.Language,
            ImmediateFrom = recipient.ImmediateFrom == Severity.Unspecified ? Never : Json.Name(recipient.ImmediateFrom),
            Digest = Json.Name(recipient.Digest),
            Detail = Json.Name(recipient.Detail),
        }),
    });
}
