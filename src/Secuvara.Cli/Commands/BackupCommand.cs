using System.CommandLine;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class BackupCommand
{
    // Several gigabytes on a slow disk, which have to be checked and copied.
    private static readonly TimeSpan s_timeout = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan s_pollInterval = TimeSpan.FromMilliseconds(500);

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine) => new("backup", Text.BackupDescription)
    {
        CreateCreate(endpoint),
        CreateRestore(endpoint, machine),
    };

    private static Command CreateCreate(IpcEndpoint endpoint)
    {
        var file = new Argument<string>("file") { Description = Text.BackupFileDescription };
        var command = new Command("create", Text.BackupCreateDescription) { file };

        command.SetAction((result, cancellationToken) =>
        {
            var path = Path.GetFullPath(result.GetRequiredValue(file));

            return ServerCall.RunAsync(
                endpoint,
                result,
                async (client, options) =>
                {
                    using var call = client.CreateBackup(
                        new CreateBackupRequest { SystemUser = Caller.SystemUser }, options);
                    await SaveAsync(call.ResponseStream, path, cancellationToken);
                    return path;
                },
                Text.BackupSaved,
                cancellationToken,
                timeout: s_timeout);
        });

        return command;
    }

    private static async Task SaveAsync(
        IAsyncStreamReader<BackupPart> parts, string path, CancellationToken cancellationToken)
    {
        // Ask for the first part before creating anything, because the server may not be there.
        if (!await parts.MoveNext(cancellationToken))
        {
            throw new RefusedException(ExitCode.ServerError, Text.BackupInterrupted);
        }

        await using var file = CreatePrivateFile(path);

        try
        {
            do
            {
                await file.WriteAsync(parts.Current.Content.Memory, cancellationToken);
            }
            while (await parts.MoveNext(cancellationToken));

            await file.FlushAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            // Half a backup is worse than none, because nobody notices until it is needed.
            await file.DisposeAsync();
            File.Delete(path);

            if (exception is RpcException or IOException)
            {
                throw new RefusedException(ExitCode.ServerError, Text.BackupInterrupted);
            }

            throw;
        }
    }

    private static FileStream CreatePrivateFile(string path)
    {
        if (File.Exists(path))
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.FileExists(path));
        }

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Options = FileOptions.Asynchronous,
        };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        try
        {
            return new FileStream(path, options);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.CannotWriteFile(path));
        }
    }

    private static Command CreateRestore(IpcEndpoint endpoint, LocalMachine machine)
    {
        var file = new Argument<string>("file") { Description = Text.BackupFileDescription };
        var yes = Confirmation.CreateOption();
        var command = new Command("restore", Text.BackupRestoreDescription) { file, yes };

        command.SetAction((result, cancellationToken) => LocalCall.RunAsync(result, async () =>
        {
            var path = Path.GetFullPath(result.GetRequiredValue(file));
            EnsureReadable(path);
            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmRestore(path));
            await RestoreAsync(endpoint, machine, path, cancellationToken);

            await result.InvocationConfiguration.Output.WriteLineAsync(Text.BackupRestored);
            return ExitCode.Success;
        }));

        return command;
    }

    private static void EnsureReadable(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new RefusedException(ExitCode.InvalidValue, Text.CannotReadFile(path));
        }
    }

    /// <summary>
    /// Puts the backup where the server finds it. The server itself checks and restores it, because
    /// only it may touch the database.
    /// </summary>
    private static async Task RestoreAsync(
        IpcEndpoint endpoint, LocalMachine machine, string path, CancellationToken cancellationToken)
    {
        var pending = Path.Combine(machine.DataDirectory, DataDirectory.PendingRestore);
        var refused = Path.Combine(machine.DataDirectory, DataDirectory.RefusedRestore);
        var incomplete = Path.Combine(machine.DataDirectory, "restore.tmp");

        machine.Services.Stop(ServiceNames.Server);

        try
        {
            File.Delete(refused);
            File.Copy(path, incomplete, overwrite: true);

            if (!OperatingSystem.IsWindows())
            {
                // Readable for the account of the server. Nobody else can enter the directory.
                File.SetUnixFileMode(
                    incomplete, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
            }

            File.Move(incomplete, pending, overwrite: true);
        }
        finally
        {
            File.Delete(incomplete);
            machine.Services.Start(ServiceNames.Server);
        }

        await WaitForServerAsync(endpoint, cancellationToken);

        if (File.Exists(refused))
        {
            File.Delete(refused);
            throw new RefusedException(ExitCode.InvalidValue, Text.BackupRefused);
        }
    }

    private static async Task WaitForServerAsync(IpcEndpoint endpoint, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(s_timeout);

        while (true)
        {
            try
            {
                using var channel = IpcChannel.Create(endpoint);
                await new Management.ManagementClient(channel).GetStatusAsync(
                    new GetStatusRequest(), cancellationToken: timeout.Token);
                return;
            }
            catch (RpcException) when (!timeout.IsCancellationRequested)
            {
                await Task.Delay(s_pollInterval, timeout.Token);
            }
            catch (Exception exception) when (
                exception is RpcException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                throw new RefusedException(ExitCode.ServiceUnavailable, Text.ServerUnreachable);
            }
        }
    }
}
