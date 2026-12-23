using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;

namespace Secuvara.Cli.Commands;

internal static class ServiceCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(LocalMachine machine) => new("service", Text.ServiceDescription)
    {
        CreateChange("start", Text.ServiceStartDescription, () =>
        {
            machine.Services.Start(ServiceNames.Server);
            machine.Services.Start(ServiceNames.Sensor);
        }),
        CreateChange("stop", Text.ServiceStopDescription, () =>
        {
            machine.Services.Stop(ServiceNames.Sensor);
            machine.Services.Stop(ServiceNames.Server);
        }),
        CreateStatus(machine),
    };

    private static Command CreateChange(string name, string description, Action change)
    {
        var command = new Command(name, description);

        command.SetAction((result, _) => LocalCall.RunAsync(result, () =>
        {
            change();
            return Task.FromResult(ExitCode.Success);
        }));

        return command;
    }

    private static Command CreateStatus(LocalMachine machine)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("status", Text.ServiceStatusDescription) { json };

        command.SetAction(async (result, _) =>
        {
            var server = machine.Services.IsRunning(ServiceNames.Server);
            var sensor = machine.Services.IsRunning(ServiceNames.Sensor);

            await result.InvocationConfiguration.Output.WriteLineAsync(result.GetValue(json)
                ? Json.Write(new { SchemaVersion, Server = server, Sensor = sensor })
                : Layout.Table([[Text.Server, Describe(server)], [Text.Sensor, Describe(sensor)]]));

            return server && sensor ? ExitCode.Success : ExitCode.ServiceUnavailable;
        });

        return command;
    }

    private static string Describe(bool isRunning) => isRunning ? Text.ServiceRunning : Text.ServiceStopped;
}
