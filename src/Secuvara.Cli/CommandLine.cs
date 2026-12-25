using System.CommandLine;
using Secuvara.Cli.Commands;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;

namespace Secuvara.Cli;

internal static class CommandLine
{
    public static async Task<int> RunAsync(
        string[] args,
        IpcEndpoint endpoint,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken,
        LocalMachine? machine = null)
    {
        machine ??= LocalMachine.Current;

        var root = new RootCommand(Text.RootDescription)
        {
            SetupCommand.Create(endpoint, machine),
            StatusCommand.Create(endpoint, machine),
            DoctorCommand.Create(endpoint, machine),
            IncidentsCommand.Create(endpoint),
            NetworkCommand.Create(endpoint),
            BlockCommand.Create(endpoint, machine),
            SensorsCommand.Create(endpoint, machine),
            RulesCommand.Create(endpoint),
            ConfigCommand.Create(endpoint, machine),
            UserCommand.Create(endpoint, machine),
            SmtpCommand.Create(endpoint, machine.ReadSecret),
            RecipientCommand.Create(endpoint),
            WebhookCommand.Create(endpoint, machine.ReadSecret),
            ThreatListCommand.Create(endpoint),
            ReportCommand.Create(endpoint),
            PentestCommand.Create(endpoint),
            SelfTestCommand.Create(endpoint, machine),
            BackupCommand.Create(endpoint, machine),
            ServiceCommand.Create(machine),
            JoinCommand.CreateJoin(machine),
            JoinCommand.CreateLeave(machine),
            DataCommand.Create(machine),
        };
        var result = root.Parse(args);

        if (result.Errors.Count > 0)
        {
            foreach (var parseError in result.Errors)
            {
                await error.WriteLineAsync(parseError.Message);
            }

            await error.WriteLineAsync(Text.UsageHint);
            return ExitCode.InvalidUsage;
        }

        return await result.InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error },
            cancellationToken);
    }
}
