using System.CommandLine;
using System.Globalization;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>Public lists of addresses that attacked others before.</summary>
internal static class ThreatListCommand
{
    private const int SchemaVersion = 1;

    // The server gives up on the other side after 30 seconds.
    private static readonly TimeSpan s_downloadTimeout = TimeSpan.FromSeconds(60);

    public static Command Create(IpcEndpoint endpoint) => new("threatlist", Text.ThreatListDescription)
    {
        CreateList(endpoint),
        CreateSet(endpoint),
        CreateUpdate(endpoint),
        CreateRemove(endpoint),
    };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.ThreatListListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListThreatListsAsync(new ListThreatListsRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateSet(IpcEndpoint endpoint)
    {
        var name = CreateName();
        var address = new Argument<string>("address") { Description = Text.ThreatListAddressDescription };
        var command = new Command("set", Text.ThreatListSetDescription) { name, address };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.SaveThreatListAsync(
                new SaveThreatListRequest
                {
                    SystemUser = Caller.SystemUser,
                    Name = result.GetRequiredValue(name),
                    Address = result.GetRequiredValue(address),
                },
                options),
            reply => reply.Result switch
            {
                SaveThreatListResult.Saved => DescribeUpdate(reply.List),
                SaveThreatListResult.InvalidName => throw Invalid(Text.WebhookInvalidName),
                SaveThreatListResult.InvalidAddress => throw Invalid(Text.WebhookInvalidAddress),
                _ => throw Invalid(Text.ThreatListTooMany),
            },
            cancellationToken,
            timeout: s_downloadTimeout));

        return command;
    }

    private static Command CreateUpdate(IpcEndpoint endpoint)
    {
        var name = CreateName();
        var command = new Command("update", Text.ThreatListUpdateDescription) { name };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.UpdateThreatListAsync(
                new UpdateThreatListRequest { Name = result.GetRequiredValue(name) }, options),
            reply => DescribeUpdate(reply.List),
            cancellationToken,
            notFound: Text.ThreatListNotFound(result.GetRequiredValue(name)),
            timeout: s_downloadTimeout));

        return command;
    }

    private static Command CreateRemove(IpcEndpoint endpoint)
    {
        var name = CreateName();
        var command = new Command("remove", Text.ThreatListRemoveDescription) { name };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.RemoveThreatListAsync(
                new RemoveThreatListRequest { SystemUser = Caller.SystemUser, Name = result.GetRequiredValue(name) }, options),
            _ => Text.ThreatListRemoved,
            cancellationToken,
            notFound: Text.ThreatListNotFound(result.GetRequiredValue(name))));

        return command;
    }

    private static Argument<string> CreateName() => new("name") { Description = Text.ThreatListNameDescription };

    private static RefusedException Invalid(string message) => new(ExitCode.InvalidValue, message);

    private static string DescribeUpdate(ThreatList list) => list.Failure == ThreatListFailureCode.Unspecified
        ? Text.ThreatListUpdated(list.Entries)
        : throw new RefusedException(ExitCode.MailNotSent, Text.ThreatListNotUpdated(DescribeFailure(list)));

    private static string Describe(ListThreatListsReply reply) => reply.Lists.Count == 0
        ? Text.NoThreatLists
        : Layout.Table([
            [Text.RecipientName, Text.Address, Text.ThreatListEntries, Text.ThreatListUpdatedAt, Text.ThreatListProblem],
            .. reply.Lists.Select(list => new[]
            {
                list.Name,
                list.Address,
                list.Entries.ToString(CultureInfo.CurrentCulture),
                list.UpdatedAt is { } updatedAt ? LocalTime.Format(updatedAt) : Text.Never,
                list.Failure == ThreatListFailureCode.Unspecified ? string.Empty : DescribeFailure(list),
            }),
        ]);

    private static string DescribeFailure(ThreatList list)
    {
        var reason = list.Failure switch
        {
            ThreatListFailureCode.Unreachable => Text.WebhookFailureUnreachable,
            ThreatListFailureCode.CertificateRefused => Text.WebhookFailureCertificateRefused,
            ThreatListFailureCode.Refused => Text.ThreatListFailureRefused,
            ThreatListFailureCode.TooLarge => Text.ThreatListFailureTooLarge,
            ThreatListFailureCode.NotAList => Text.ThreatListFailureNotAList,
            _ => Text.Unknown,
        };

        return list.FailureDetail.Length == 0 ? reason : $"{reason} ({list.FailureDetail})";
    }

    private static string ToJson(ListThreatListsReply reply) => Json.Write(new
    {
        SchemaVersion,
        ThreatLists = reply.Lists.Select(list => new
        {
            list.Name,
            list.Address,
            list.Entries,
            UpdatedAt = list.UpdatedAt?.ToDateTimeOffset(),
            Failure = list.Failure == ThreatListFailureCode.Unspecified ? null : Json.Name(list.Failure),
            FailureDetail = list.FailureDetail.Length > 0 ? list.FailureDetail : null,
        }),
    });
}
