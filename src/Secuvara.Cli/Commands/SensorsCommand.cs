using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

/// <summary>Decides on the server which other machines may report to it.</summary>
internal static class SensorsCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine) => new("sensors", Text.SensorsDescription)
    {
        CreateList(endpoint),
        CreateAdd(endpoint),
        CreateRevoke(endpoint, machine),
    };

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.SensorsListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.GetStatusAsync(new GetStatusRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateAdd(IpcEndpoint endpoint)
    {
        var name = new Argument<string>("name") { Description = Text.SensorNameDescription };
        var command = new Command("add", Text.SensorsAddDescription) { name };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.CreateJoinCodeAsync(
                new CreateJoinCodeRequest { SystemUser = Caller.SystemUser, Name = result.GetRequiredValue(name) },
                options),
            reply => reply.Error switch
            {
                JoinCodeError.None => Layout.Lines([
                    Text.JoinInstructions((int)reply.ValidFor.ToTimeSpan().TotalMinutes),
                    string.Empty,
                    $"  secuvara join {Text.ServerPlaceholder}:{reply.Port}",
                    string.Empty,
                    Text.JoinCodeLabel,
                    string.Empty,
                    $"  {reply.Code}",
                ]),
                JoinCodeError.NotListening => throw new RefusedException(ExitCode.InvalidValue, Text.NotListening),
                JoinCodeError.NameTaken => throw new RefusedException(
                    ExitCode.InvalidValue, Text.SensorNameTaken(result.GetRequiredValue(name))),
                _ => throw new RefusedException(
                    ExitCode.InvalidValue, Text.InvalidSensorName(result.GetRequiredValue(name))),
            },
            cancellationToken));

        return command;
    }

    private static Command CreateRevoke(IpcEndpoint endpoint, LocalMachine machine)
    {
        var name = new Argument<string>("name") { Description = Text.SensorNameDescription };
        var yes = Confirmation.CreateOption();
        var command = new Command("revoke", Text.SensorsRevokeDescription) { name, yes };

        command.SetAction((result, cancellationToken) => LocalCall.RunAsync(result, async () =>
        {
            var wanted = result.GetRequiredValue(name);
            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmRevoke(wanted));

            return await ServerCall.RunAsync(
                endpoint,
                result,
                (client, options) => client.RevokeSensorAsync(
                    new RevokeSensorRequest { SystemUser = Caller.SystemUser, Name = wanted }, options),
                _ => Text.SensorRevoked(wanted),
                cancellationToken,
                notFound: Text.SensorNotFound(wanted));
        }));

        return command;
    }

    private static string Describe(GetStatusReply reply) => reply.Joined.Count == 0
        ? Text.NoSensors
        : Layout.Table([
            [Text.Machine, Text.Sensor, Text.LastSeenTitle],
            .. reply.Joined.Select(sensor => new[]
            {
                sensor.Name,
                StatusCommand.Describe(sensor.Status),
                sensor.Status.LastSeenAt is null ? string.Empty : LocalTime.Format(sensor.Status.LastSeenAt),
            }),
        ]);

    private static string ToJson(GetStatusReply reply) => Json.Write(new
    {
        SchemaVersion,
        Sensors = reply.Joined.Select(sensor => new
        {
            sensor.Name,
            JoinedAtUtc = sensor.JoinedAt.ToDateTimeOffset(),
            Status = StatusReport.ToPart(sensor.Status),
        }),
    });
}
