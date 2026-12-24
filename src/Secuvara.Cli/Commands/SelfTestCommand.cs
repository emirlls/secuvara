using System.CommandLine;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class SelfTestCommand
{
    private const int SchemaVersion = 1;

    private static readonly TimeSpan s_pollInterval = TimeSpan.FromSeconds(1);

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var wait = new Option<int>("--wait")
        {
            Description = Text.SelfTestWaitDescription,
            DefaultValueFactory = _ => 120, // IIS writes its log once a minute, and a new log is found within half a minute.
        };
        wait.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is < 1 or > 240)
            {
                result.AddError(Text.InvalidWait);
            }
        });
        var command = new Command("selftest", Text.SelfTestDescription) { json, wait };

        command.SetAction(async (result, cancellationToken) =>
        {
            var patience = TimeSpan.FromSeconds(result.GetValue(wait));
            var isMissed = false;

            await result.InvocationConfiguration.Error.WriteLineAsync(Text.SelfTestRunning);
            var exitCode = await ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => RunAsync(client, options, machine, patience),
                test =>
                {
                    isMissed = test.Checks.Any(check => !IsFine(check.Outcome));
                    return result.GetValue(json) ? ToJson(test) : Describe(test);
                },
                cancellationToken,
                timeout: patience + TimeSpan.FromMinutes(1));

            return exitCode == ExitCode.Success && isMissed ? ExitCode.SelfTestFailed : exitCode;
        });

        return command;
    }

    private static async Task<SelfTest> RunAsync(
        Management.ManagementClient client, CallOptions options, LocalMachine machine, TimeSpan patience)
    {
        var test = await client.StartSelfTestAsync(new StartSelfTestRequest { SystemUser = Caller.SystemUser }, options);
        var traces = await machine.LeaveTraces(test.Mark, options.CancellationToken);

        test = await client.RecordSelfTestAsync(new RecordSelfTestRequest { Id = test.Id, Traces = { traces } }, options);

        for (var waited = TimeSpan.Zero;
            waited < patience && test.Checks.Any(check => check.Outcome == SelfTestOutcome.Waiting);
            waited += s_pollInterval)
        {
            await Task.Delay(s_pollInterval, options.CancellationToken);
            var latest = await client.GetSelfTestAsync(new GetSelfTestRequest(), options);

            if (latest.Id != test.Id)
            {
                throw new RefusedException(ExitCode.Canceled, Text.SelfTestReplaced);
            }

            test = latest;
        }

        return test;
    }

    // Whoever asked wants to know now. The panel shows it when a trace arrives later.
    private static bool IsFine(SelfTestOutcome outcome) =>
        outcome is SelfTestOutcome.Noticed or SelfTestOutcome.NothingToTest;

    private static string Describe(SelfTest test) => Layout.Lines([
        .. test.Checks.SelectMany(check => new[]
        {
            $"{Describe(check.Kind)}: {Describe(check)}",
        }),
        "",
        Text.SelfTestLimits,
    ]);

    private static string Describe(SelfTestKind kind) => kind switch
    {
        SelfTestKind.Login => Text.SelfTestLogin,
        SelfTestKind.Website => Text.SelfTestWebsite,
        _ => Text.Unknown,
    };

    private static string Describe(SelfTestCheck check) => check switch
    {
        { Outcome: SelfTestOutcome.Noticed, RuleIds.Count: > 0 } =>
            Text.SelfTestDetected(check.Source, string.Join(", ", check.RuleIds)),
        { Outcome: SelfTestOutcome.Noticed, Kind: SelfTestKind.Website } => Text.SelfTestNoRule(check.Source),
        { Outcome: SelfTestOutcome.Noticed } => Text.SelfTestSeen(check.Source),
        { Outcome: SelfTestOutcome.NothingToTest, Kind: SelfTestKind.Login } => Text.SelfTestNoLogin,
        { Outcome: SelfTestOutcome.NothingToTest } => Text.SelfTestNoWebsite,
        { Outcome: SelfTestOutcome.Failed } => Text.SelfTestNotLeft,
        _ => Text.SelfTestMissed,
    };

    private static string ToJson(SelfTest test) => Json.Write(new
    {
        SchemaVersion,
        StartedAtUtc = test.StartedAt.ToDateTimeOffset(),
        Checks = test.Checks.Select(check => new
        {
            Kind = Json.Name(check.Kind),
            Outcome = Json.Name(check.Outcome == SelfTestOutcome.Waiting ? SelfTestOutcome.Missed : check.Outcome),
            Source = check.HasSource ? check.Source : null,
            RuleIds = check.RuleIds.ToArray(),
        }),
    });
}
