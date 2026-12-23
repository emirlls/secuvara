using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;

namespace Secuvara.Cli.Commands;

internal static class DataCommand
{
    // Only what Secuvara creates. A wrong path in the environment must not empty some other folder.
    private static readonly string[] s_files = ["secuvara.db*", "restore.*", "backup-*.tmp"];
    private static readonly string[] s_directories = ["keys", "backups"];

    public static Command Create(LocalMachine machine) => new("data", Text.DataDescription) { CreateDelete(machine) };

    private static Command CreateDelete(LocalMachine machine)
    {
        var yes = Confirmation.CreateOption();
        var command = new Command("delete", Text.DataDeleteDescription) { yes };

        command.SetAction((result, _) => LocalCall.RunAsync(result, async () =>
        {
            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmDelete(machine.DataDirectory));
            machine.Services.Stop(ServiceNames.Sensor);
            machine.Services.Stop(ServiceNames.Server);
            Delete(machine.DataDirectory);

            await result.InvocationConfiguration.Output.WriteLineAsync(Text.DataDeleted);
            return ExitCode.Success;
        }));

        return command;
    }

    private static void Delete(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in s_files.SelectMany(pattern => Directory.GetFiles(directory, pattern)))
        {
            File.Delete(file);
        }

        foreach (var child in s_directories.Select(name => Path.Combine(directory, name)).Where(Directory.Exists))
        {
            Directory.Delete(child, recursive: true);
        }
    }
}
