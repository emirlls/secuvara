using System.CommandLine;
using System.Globalization;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class StatusCommand
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    public static Command Create(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("status", Text.StatusDescription) { json };

        command.SetAction((result, cancellationToken) =>
        {
            var configuration = result.InvocationConfiguration;
            return ExecuteAsync(
                endpoint, result.GetValue(json), configuration.Output, configuration.Error, cancellationToken);
        });

        return command;
    }

    private static async Task<int> ExecuteAsync(
        IpcEndpoint endpoint,
        bool asJson,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        try
        {
            using var channel = IpcChannel.Create(endpoint);
            var status = await new Management.ManagementClient(channel).GetStatusAsync(
                new GetStatusRequest(),
                deadline: DateTime.UtcNow + s_timeout,
                cancellationToken: cancellationToken);

            await output.WriteLineAsync(asJson ? StatusReport.From(status).ToJson() : Describe(status));
            return ExitCode.Success;
        }
        catch (RpcException exception) when (!cancellationToken.IsCancellationRequested)
        {
            var exitCode = IpcFailure.ToExitCode(exception);

            if (asJson)
            {
                await output.WriteLineAsync(StatusReport.Unreachable.ToJson());
            }

            await error.WriteLineAsync(
                exitCode == ExitCode.PermissionDenied ? Text.PermissionDenied : Text.ServerUnreachable);
            return exitCode;
        }
    }

    private static string Describe(GetStatusReply status)
    {
        var width = Math.Max(Text.Server.Length, Text.Sensor.Length) + 2;
        var server = $"{Text.ServerRunning} (v{status.Server.Version}, {Text.Since(Local(status.Server.StartedAt))})";
        var sensor = status.Sensor.Connection switch
        {
            SensorConnection.Connected => $"{Text.SensorConnected} (v{status.Sensor.Version})",
            SensorConnection.Lost =>
                $"{Text.SensorLost} (v{status.Sensor.Version}, {Text.LastSeen(Local(status.Sensor.LastSeenAt))})",
            SensorConnection.NeverConnected => Text.SensorNeverConnected,
            _ => Text.Unknown,
        };

        return $"{Text.Server.PadRight(width)}{server}{Environment.NewLine}{Text.Sensor.PadRight(width)}{sensor}";
    }

    private static string Local(Google.Protobuf.WellKnownTypes.Timestamp timestamp) =>
        timestamp.ToDateTimeOffset().ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}
