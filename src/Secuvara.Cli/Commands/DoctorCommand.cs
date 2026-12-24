using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;

namespace Secuvara.Cli.Commands;

internal static class DoctorCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("doctor", Text.DoctorDescription) { json };

        command.SetAction((result, cancellationToken) => LocalCall.RunAsync(result, async () =>
        {
            var findings = await new Examination(endpoint, machine).RunAsync(cancellationToken);

            await result.InvocationConfiguration.Output.WriteLineAsync(
                result.GetValue(json) ? ToJson(findings) : Describe(findings));

            return findings.Any(finding => finding.State == FindingState.Problem)
                ? ExitCode.ProblemsFound
                : ExitCode.Success;
        }));

        return command;
    }

    private static string Describe(IReadOnlyList<Finding> findings) => Layout.Lines([
        Layout.Table([.. findings.Select(finding => new[] { Describe(finding.State), finding.Subject, finding.Detail })]),
        string.Empty,
        Text.DoctorSummary(
            findings.Count(finding => finding.State == FindingState.Problem),
            findings.Count(finding => finding.State == FindingState.Warning)),
    ]);

    private static string Describe(FindingState state) => state switch
    {
        FindingState.Good => Text.FindingGood,
        FindingState.Warning => Text.FindingWarning,
        _ => Text.FindingProblem,
    };

    private static string ToJson(IReadOnlyList<Finding> findings) => Json.Write(new
    {
        SchemaVersion,
        Findings = findings.Select(finding => new { finding.Id, State = Json.Name(finding.State), finding.Subject, finding.Detail }),
    });
}
