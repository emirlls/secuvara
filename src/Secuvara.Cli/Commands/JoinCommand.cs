using System.CommandLine;
using Google.Protobuf;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;

namespace Secuvara.Cli.Commands;

/// <summary>Lets a server on another machine watch this one, or ends that.</summary>
internal static class JoinCommand
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(20);

    public static Command CreateJoin(LocalMachine machine)
    {
        var server = new Argument<string>("server") { Description = Text.JoinServerDescription };
        var yes = Confirmation.CreateOption();
        var command = new Command("join", Text.JoinDescription) { server, yes };

        command.SetAction((result, cancellationToken) => LocalCall.RunAsync(result, async () =>
        {
            if (!ServerAddress.TryParse(result.GetRequiredValue(server), out var address))
            {
                throw new RefusedException(
                    ExitCode.InvalidValue, Text.InvalidServerAddress(result.GetRequiredValue(server)));
            }

            if (File.Exists(machine.ConnectionFile))
            {
                throw new RefusedException(ExitCode.InvalidValue, Text.AlreadyJoined);
            }

            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmJoin(address.ToString()));

            if (!JoinCode.TryParse(machine.ReadSecret(Text.JoinCodePrompt), out var code))
            {
                throw new RefusedException(ExitCode.InvalidValue, Text.InvalidJoinCode);
            }

            var name = await JoinAsync(machine, address, code, cancellationToken);

            machine.Services.AllowConnection(ServiceNames.Sensor, address.Host);
            Restart(machine);

            await result.InvocationConfiguration.Output.WriteLineAsync(Text.Joined(address.ToString(), name));
            return ExitCode.Success;
        }));

        return command;
    }

    public static Command CreateLeave(LocalMachine machine)
    {
        var yes = Confirmation.CreateOption();
        var command = new Command("leave", Text.LeaveDescription) { yes };

        command.SetAction((result, _) => LocalCall.RunAsync(result, async () =>
        {
            if (!File.Exists(machine.ConnectionFile))
            {
                throw new RefusedException(ExitCode.NotFound, Text.NotJoined);
            }

            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmLeave);
            File.Delete(machine.ConnectionFile);
            machine.Services.DenyConnections(ServiceNames.Sensor);
            Restart(machine);

            await result.InvocationConfiguration.Output.WriteLineAsync(Text.Left);
            return ExitCode.Success;
        }));

        return command;
    }

    /// <summary>Returns the name that the server uses for this machine.</summary>
    private static async Task<string> JoinAsync(
        LocalMachine machine, ServerAddress address, JoinCode code, CancellationToken cancellationToken)
    {
        var incomplete = $"{machine.ConnectionFile}.tmp";
        var connection = new ServerConnection(
            address, code.ServerFingerprint, PinnedCertificate.CreatePem("Secuvara sensor"));

        try
        {
            // The code works once, so make sure first that the result can be saved.
            await using (var file = ServerConnection.CreateFile(incomplete))
            {
                connection.Save(file);
            }

            using var channel = RemoteChannel.Create(connection);
            var reply = await new SensorEnrollment.SensorEnrollmentClient(channel).JoinAsync(
                new JoinRequest { Secret = ByteString.CopyFrom(code.Secret) },
                deadline: DateTime.UtcNow + s_timeout,
                cancellationToken: cancellationToken);

            File.Move(incomplete, machine.ConnectionFile);
            return reply.Name;
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.PermissionDenied)
        {
            throw new RefusedException(ExitCode.PermissionDenied, Text.JoinCodeRefused);
        }
        catch (RpcException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RefusedException(ExitCode.ServiceUnavailable, Text.JoinServerUnreachable(address.ToString()));
        }
        finally
        {
            File.Delete(incomplete);
        }
    }

    // Both look only when they start whether this machine joined a server.
    private static void Restart(LocalMachine machine)
    {
        machine.Services.Stop(ServiceNames.Sensor);
        machine.Services.Stop(ServiceNames.Server);
        machine.Services.Start(ServiceNames.Server);
        machine.Services.Start(ServiceNames.Sensor);
    }
}
