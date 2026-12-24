using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Startup;

namespace Secuvara.Cli.Commands;

internal static class ConfigCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine) => new("config", Text.ConfigDescription)
    {
        CreateShow(endpoint),
        CreateGet(endpoint),
        CreateSet(endpoint),
        CreateValidate(machine),
        CreateExport(endpoint),
        CreateImport(endpoint, machine),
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

    private static Command CreateValidate(LocalMachine machine)
    {
        var file = new Argument<string?>("file")
        {
            Description = Text.ConfigValidateFileDescription,
            Arity = ArgumentArity.ZeroOrOne,
        };
        var command = new Command("validate", Text.ConfigValidateDescription) { file };

        command.SetAction((result, _) => LocalCall.RunAsync(result, async () =>
        {
            var given = result.GetValue(file);

            if (given is not null && !File.Exists(given))
            {
                throw new RefusedException(ExitCode.InvalidValue, Text.CannotReadFile(given));
            }

            await result.InvocationConfiguration.Output.WriteLineAsync(
                Validate(given is null ? machine.StartupFile : Path.GetFullPath(given)));
            return ExitCode.Success;
        }));

        return command;
    }

    /// <summary>Returns what is good about the startup file.</summary>
    /// <exception cref="RefusedException">The server or the sensor would not start with it.</exception>
    public static string Validate(string path)
    {
        try
        {
            StartupFile.Validate(path);
        }
        catch (InvalidStartupFileException exception)
        {
            throw new RefusedException(ExitCode.InvalidValue, exception.Message);
        }

        return File.Exists(path) ? Text.StartupFileValid(path) : Text.StartupFileMissing(path);
    }

    private static Command CreateExport(IpcEndpoint endpoint)
    {
        var file = new Argument<string>("file") { Description = Text.ConfigFileDescription };
        var command = new Command("export", Text.ConfigExportDescription) { file };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListSettingsAsync(new ListSettingsRequest(), options),
            reply => TextFile.Save(result.GetRequiredValue(file), ToJson(reply)),
            cancellationToken));

        return command;
    }

    private static Command CreateImport(IpcEndpoint endpoint, LocalMachine machine)
    {
        var file = new Argument<string>("file") { Description = Text.ConfigFileDescription };
        var yes = Confirmation.CreateOption();
        var command = new Command("import", Text.ConfigImportDescription) { file, yes };

        command.SetAction((result, cancellationToken) => LocalCall.RunAsync(result, async () =>
        {
            var wanted = JsonFile.Read<SettingsFile>(result.GetRequiredValue(file));

            if (wanted.SchemaVersion != SchemaVersion)
            {
                throw new RefusedException(
                    ExitCode.InvalidValue, Text.UnknownSchemaVersion(result.GetRequiredValue(file), SchemaVersion));
            }

            var current = await ServerCall.AskAsync(
                endpoint,
                async (client, options) => await client.ListSettingsAsync(new ListSettingsRequest(), options),
                cancellationToken);
            var before = current.Settings.ToDictionary(setting => setting.Key, setting => setting.Value);
            var changes = wanted.Settings.Where(setting => before.GetValueOrDefault(setting.Key) != setting.Value).ToList();
            var output = result.InvocationConfiguration.Output;

            if (changes.Count == 0)
            {
                await output.WriteLineAsync(Text.NoDifferences);
                return ExitCode.Success;
            }

            await output.WriteLineAsync(Layout.Table([
                [Text.Key, Text.Now, Text.Then],
                .. changes.Select(change => new[]
                {
                    change.Key,
                    ToCell(before.GetValueOrDefault(change.Key)),
                    ToCell(change.Value),
                }),
            ]));
            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmImport(changes.Count));
            await SaveAsync(endpoint, changes, current.Version, cancellationToken);

            await output.WriteLineAsync(Text.Saved);
            return ExitCode.Success;
        }));

        return command;
    }

    /// <summary>Saves all settings or, when the server refuses one of them, none.</summary>
    /// <exception cref="RefusedException">Nothing was saved.</exception>
    public static async Task SaveAsync(
        IpcEndpoint endpoint,
        IEnumerable<KeyValuePair<string, string>> changes,
        int seenVersion,
        CancellationToken cancellationToken)
    {
        var request = new ChangeSettingsRequest { SystemUser = Caller.SystemUser, Version = seenVersion };

        foreach (var (key, value) in changes)
        {
            request.Values[key] = value;
        }

        var reply = await ServerCall.AskAsync(
            endpoint, async (client, options) => await client.ChangeSettingsAsync(request, options), cancellationToken);

        if (reply.Result != ChangeResult.Saved)
        {
            throw new RefusedException(ExitCode.InvalidValue, reply.Result switch
            {
                ChangeResult.Invalid => Text.InvalidValue(reply.Key, reply.Allowed),
                ChangeResult.Unknown => Text.SettingNotFound(reply.Key),
                ChangeResult.Conflict => Text.SettingsConflict,
                _ => Text.ServerError,
            });
        }
    }

    private static string ToCell(string? value) => string.IsNullOrEmpty(value) ? "-" : Layout.Shorten(value.ReplaceLineEndings(" "));

    private static string Describe(ListSettingsReply reply) => Layout.Table([
        [Text.Key, Text.Value, Text.Allowed],
        .. reply.Settings.Select(setting => new[] { setting.Key, Layout.Shorten(setting.Value), setting.Allowed }),
    ]);

    private static string ToJson(ListSettingsReply reply) => Json.Write(new
    {
        SchemaVersion,
        Settings = reply.Settings.ToDictionary(setting => setting.Key, setting => setting.Value),
    });

    private sealed record SettingsFile(int SchemaVersion, IReadOnlyDictionary<string, string> Settings);
}
