using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class StatusCommand
{
    public static Command Create(IpcEndpoint endpoint, LocalMachine machine)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("status", Text.StatusDescription) { json };

        command.SetAction(async (result, cancellationToken) =>
        {
            var asJson = result.GetValue(json);
            var output = result.InvocationConfiguration.Output;

            if (File.Exists(machine.ConnectionFile))
            {
                return await LocalCall.RunAsync(
                    result, () => JoinedStatus.WriteAsync(machine, output, asJson, cancellationToken));
            }

            var exitCode = await ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.GetStatusAsync(new GetStatusRequest(), options),
                status => asJson ? StatusReport.From(status).ToJson() : Describe(status),
                cancellationToken);

            if (asJson && exitCode != ExitCode.Success)
            {
                await output.WriteLineAsync(StatusReport.Unreachable.ToJson());
            }

            return exitCode;
        });

        return command;
    }

    private static string Describe(GetStatusReply status)
    {
        var width = Math.Max(Text.Server.Length, Text.Sensor.Length) + 2;
        var started = Text.Since(LocalTime.Format(status.Server.StartedAt));
        // What a lost sensor said about its sources no longer means anything.
        var sources = status.Sensor.Connection == SensorConnection.Connected
            ? status.Sensor.Sources.Select(source => $"{new string(' ', width)}{source.Name}: {Describe(source.State)}")
            : [];

        return string.Join(Environment.NewLine, [
            $"{Text.Server.PadRight(width)}{Text.ServerRunning} (v{status.Server.Version}, {started})",
            $"{Text.Sensor.PadRight(width)}{Describe(status.Sensor)}",
            .. sources,
            .. status.Joined.Select(joined => $"{joined.Name}: {Describe(joined.Status)}"),
        ]);
    }

    public static string Describe(SensorStatus sensor)
    {
        var state = sensor.Connection switch
        {
            SensorConnection.Connected => $"{Text.SensorConnected} (v{sensor.Version})",
            SensorConnection.Lost =>
                $"{Text.SensorLost} (v{sensor.Version}, {Text.LastSeen(LocalTime.Format(sensor.LastSeenAt))})",
            SensorConnection.NeverConnected => Text.SensorNeverConnected,
            _ => Text.Unknown,
        };

        return sensor.ClockDifference is { } difference
            ? $"{state}, {Text.ClockWrong((int)difference.ToTimeSpan().TotalSeconds)}"
            : state;
    }

    private static string Describe(SourceState state) => state switch
    {
        SourceState.Starting => Text.SourceStarting,
        SourceState.Working => Text.SourceWorking,
        SourceState.PermissionDenied => Text.SourcePermissionDenied,
        SourceState.NotFound => Text.SourceNotFound,
        SourceState.Failed => Text.SourceFailed,
        SourceState.NotConfigured => Text.SourceNotConfigured,
        SourceState.TurnedOff => Text.SourceTurnedOff,
        _ => Text.Unknown,
    };
}
