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
        Func<string, string>? readSecret = null)
    {
        var root = new RootCommand(Text.RootDescription)
        {
            StatusCommand.Create(endpoint),
            IncidentsCommand.Create(endpoint),
            NetworkCommand.Create(endpoint),
            RulesCommand.Create(endpoint),
            ConfigCommand.Create(endpoint),
            UserCommand.Create(endpoint),
            SmtpCommand.Create(endpoint, readSecret ?? SecretInput.Read),
            RecipientCommand.Create(endpoint),
            ReportCommand.Create(endpoint),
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
