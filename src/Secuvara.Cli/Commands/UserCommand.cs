using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class UserCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint) => new("user", Text.UserDescription)
    {
        CreateSetupCode(endpoint),
        CreateList(endpoint),
        CreateSwitch(endpoint, "enable", Text.UserEnableDescription, isEnabled: true),
        CreateSwitch(endpoint, "disable", Text.UserDisableDescription, isEnabled: false),
        CreateResetMfa(endpoint),
    };

    private static Command CreateSetupCode(IpcEndpoint endpoint)
    {
        var command = new Command("setup-code", Text.SetupCodeDescription);

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.CreateSetupCodeAsync(
                new CreateSetupCodeRequest { SystemUser = Caller.SystemUser }, options),
            reply => Layout.Lines([
                Text.SetupCode(reply.PanelAddress, (int)reply.ValidFor.ToTimeSpan().TotalMinutes),
                string.Empty,
                $"  {reply.Code}",
            ]),
            cancellationToken));

        return command;
    }

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.UserListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListUsersAsync(new ListUsersRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateSwitch(IpcEndpoint endpoint, string command, string description, bool isEnabled)
    {
        var name = new Argument<string>("name") { Description = Text.UserNameDescription };
        var result = new Command(command, description) { name };

        result.SetAction((parsed, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            parsed,
            (client, options) => client.SetUserEnabledAsync(
                new SetUserEnabledRequest
                {
                    SystemUser = Caller.SystemUser,
                    Name = parsed.GetRequiredValue(name),
                    IsEnabled = isEnabled,
                },
                options),
            reply => reply.IsSaved
                ? Text.Saved
                : throw new RefusedException(ExitCode.InvalidValue, Text.LastAdministrator),
            cancellationToken,
            notFound: Text.UserNotFound(parsed.GetRequiredValue(name))));

        return result;
    }

    private static Command CreateResetMfa(IpcEndpoint endpoint)
    {
        var name = new Argument<string>("name") { Description = Text.UserNameDescription };
        var command = new Command("reset-mfa", Text.UserResetMfaDescription) { name };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ResetMfaAsync(
                new ResetMfaRequest { SystemUser = Caller.SystemUser, Name = result.GetRequiredValue(name) }, options),
            _ => Text.MfaReset(result.GetRequiredValue(name)),
            cancellationToken,
            notFound: Text.UserNotFound(result.GetRequiredValue(name))));

        return command;
    }

    private static string Describe(ListUsersReply reply) => reply.Users.Count == 0
        ? Text.NoUsers
        : Layout.Table([
            [Text.User, Text.Role, Text.State, Text.Mfa],
            .. reply.Users.Select(user => new[]
            {
                user.Name,
                Describe(user.Role),
                OnOff(user.IsEnabled),
                OnOff(user.IsMfaEnabled),
            }),
        ]);

    private static string Describe(Role role) => role switch
    {
        Role.Viewer => Text.RoleViewer,
        Role.Analyst => Text.RoleAnalyst,
        Role.Administrator => Text.RoleAdministrator,
        _ => Text.Unknown,
    };

    private static string OnOff(bool value) => value ? Text.Enabled : Text.Disabled;

    private static string ToJson(ListUsersReply reply) => Json.Write(new
    {
        SchemaVersion,
        Users = reply.Users.Select(user => new
        {
            user.Name,
            Role = Json.Name(user.Role),
            user.IsEnabled,
            user.IsMfaEnabled,
        }),
    });
}
