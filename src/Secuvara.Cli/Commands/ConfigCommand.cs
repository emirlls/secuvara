using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class ConfigCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint) => new("config", Text.ConfigDescription)
    {
        CreateShow(endpoint),
        CreateGet(endpoint),
        CreateSet(endpoint),
    };

    private static Command CreateShow(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("show", Text.ConfigShowDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListSettingsAsync(new ListSettingsRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateGet(IpcEndpoint endpoint)
    {
        var key = new Argument<string>("key") { Description = Text.SettingKeyDescription };
        var command = new Command("get", Text.ConfigGetDescription) { key };

        command.SetAction((result, cancellationToken) =>
        {
            var wanted = result.GetRequiredValue(key);

            return ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.ListSettingsAsync(new ListSettingsRequest(), options),
                reply => reply.Settings.FirstOrDefault(setting => setting.Key == wanted)?.Value
                    ?? throw new RefusedException(ExitCode.NotFound, Text.SettingNotFound(wanted)),
                cancellationToken);
        });

        return command;
    }

    private static Command CreateSet(IpcEndpoint endpoint)
    {
        var key = new Argument<string>("key") { Description = Text.SettingKeyDescription };
        var value = new Argument<string>("value") { Description = Text.SettingValueDescription };
        var command = new Command("set", Text.ConfigSetDescription) { key, value };

        command.SetAction((result, cancellationToken) =>
        {
            var changed = result.GetRequiredValue(key);

            return ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.ChangeSettingAsync(
                    new ChangeSettingRequest
                    {
                        SystemUser = Caller.SystemUser,
                        Key = changed,
                        Value = result.GetRequiredValue(value),
                    },
                    options),
                reply => reply.Result == ChangeResult.Saved
                    ? Text.Saved
                    : throw new RefusedException(ExitCode.InvalidValue, Text.InvalidValue(changed, reply.Allowed)),
                cancellationToken,
                notFound: Text.SettingNotFound(changed));
        });

        return command;
    }

    private static string Describe(ListSettingsReply reply) => Layout.Table([
        [Text.Key, Text.Value, Text.Allowed],
        .. reply.Settings.Select(setting => new[] { setting.Key, Layout.Shorten(setting.Value), setting.Allowed }),
    ]);

    private static string ToJson(ListSettingsReply reply) => Json.Write(new
    {
        SchemaVersion,
        Settings = reply.Settings.ToDictionary(setting => setting.Key, setting => setting.Value),
    });
}
