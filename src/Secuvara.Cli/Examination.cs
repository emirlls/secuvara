using Secuvara.Cli.Commands;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli;

/// <summary>Looks for everything on this machine that would keep Secuvara from working. Changes nothing.</summary>
internal sealed class Examination(IpcEndpoint endpoint, LocalMachine machine)
{
    private const long LowDiskSpace = 1024L * 1024 * 1024;

    // The server starts to delete events early at the same point.
    private const double NearlyFull = 0.9;

    private readonly List<Finding> _findings = [];

    /// <summary>Works without the server too, and then says less.</summary>
    public async Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var isJoined = File.Exists(machine.ConnectionFile);

        await CheckAsync("startupFile", Text.StartupFile, () => Good(ConfigCommand.Validate(machine.StartupFile)));
        await CheckFolderAsync("configFolder", Text.ConfigFolder, Path.GetDirectoryName(machine.StartupFile)!, mayRead: true);
        await CheckServiceAsync("sensorService", Text.SensorService, ServiceNames.Sensor);

        if (isJoined)
        {
            await CheckJoinedAsync(cancellationToken);
            return _findings;
        }

        await CheckFolderAsync("dataFolder", Text.DataFolder, machine.DataDirectory, mayRead: false);
        await CheckAsync("diskSpace", Text.DiskSpace, ExamineDisk);
        await CheckServiceAsync("serverService", Text.ServerService, ServiceNames.Server);
        await CheckServerAsync(cancellationToken);
        return _findings;
    }

    private Task CheckFolderAsync(string id, string subject, string path, bool mayRead) => CheckAsync(id, subject, () =>
        !Directory.Exists(path) ? Warning(Text.FolderMissing(path))
        : FolderAccess.FindStranger(path, mayRead) is { } stranger ? Problem(Text.FolderOpen(path, stranger))
        : Good(path));

    private Result ExamineDisk()
    {
        if (!Directory.Exists(machine.DataDirectory))
        {
            return Warning(Text.FolderMissing(machine.DataDirectory));
        }

        var free = new DriveInfo(Path.GetFullPath(machine.DataDirectory)).AvailableFreeSpace;
        var text = Text.DiskFree(StatusCommand.ToGigabytes(free));
        return free < LowDiskSpace ? Problem(text) : Good(text);
    }

    private Task CheckServiceAsync(string id, string subject, string service) => CheckAsync(id, subject, () =>
        machine.Services.IsRunning(service) ? Good(Text.ServiceRunning) : Problem(Text.ServiceStopped));

    private Task CheckJoinedAsync(CancellationToken cancellationToken) =>
        CheckAsync("server", Text.Server, async () =>
        {
            var connection = JoinedStatus.Load(machine.ConnectionFile);
            var server = connection.Server.ToString();

            return await JoinedStatus.IsAcceptedAsync(connection, cancellationToken)
                ? Good(Text.ReportsTo(server))
                : Problem(Text.NotAccepted(server));
        });

    private async Task CheckServerAsync(CancellationToken cancellationToken)
    {
        GetStatusReply? status = null;
        GetMailReply? mail = null;
        ListUsersReply? users = null;

        await CheckAsync("server", Text.Server, async () =>
        {
            await ServerCall.AskAsync(
                endpoint,
                async (client, options) =>
                {
                    status = await client.GetStatusAsync(new GetStatusRequest(), options);
                    mail = await client.GetMailAsync(new GetMailRequest(), options);
                    users = await client.ListUsersAsync(new ListUsersRequest(), options);
                    return true;
                },
                cancellationToken);
            return Good($"{Text.ServerRunning} (v{status!.Server.Version})");
        });

        if (status is null || mail is null || users is null)
        {
            return;
        }

        AddSensor("sensor", Text.Sensor, status.Sensor);

        foreach (var joined in status.Joined)
        {
            AddSensor($"sensor:{joined.Name}", joined.Name, joined.Status);
        }

        Add("storage", Text.Storage, new Result(
            status.Storage.UsedBytes < status.Storage.LimitBytes * NearlyFull ? FindingState.Good : FindingState.Warning,
            StatusCommand.Describe(status.Storage)));
        Add("administrator", Text.RoleAdministrator, users.Users.Any(IsActiveAdministrator)
            ? Good(string.Join(", ", users.Users.Where(IsActiveAdministrator).Select(user => user.Name)))
            : Warning(Text.NoAdministrator));
        Add("mail", Text.MailServer, mail.IsConfigured ? Good(Text.MailConfigured) : Warning(Text.MailNotConfiguredHint));
        Add("recipients", Text.Recipient, mail.Recipients.Count > 0
            ? Good($"{mail.Recipients.Count}")
            : Warning(Text.NoRecipients));
    }

    private void AddSensor(string id, string subject, SensorStatus sensor)
    {
        Add(id, subject, new Result(
            sensor.Connection != SensorConnection.Connected ? FindingState.Problem
                : sensor.ClockDifference is not null ? FindingState.Warning
                : FindingState.Good,
            StatusCommand.Describe(sensor)));

        // What a lost sensor said about its sources no longer means anything.
        if (sensor.Connection != SensorConnection.Connected)
        {
            return;
        }

        foreach (var source in sensor.Sources)
        {
            Add($"{id}/{source.Name}", $"{subject}: {source.Name}", new Result(
                source.State is SourceState.PermissionDenied or SourceState.NotFound or SourceState.Failed
                    ? FindingState.Problem
                    : FindingState.Good,
                StatusCommand.Describe(source.State)));
        }
    }

    private Task CheckAsync(string id, string subject, Func<Result> examine) =>
        CheckAsync(id, subject, () => Task.FromResult(examine()));

    /// <summary>One thing that cannot be examined must not hide the others.</summary>
    private async Task CheckAsync(string id, string subject, Func<Task<Result>> examine)
    {
        try
        {
            Add(id, subject, await examine());
        }
        catch (RefusedException exception)
        {
            Add(id, subject, Problem(exception.Message));
        }
        catch (UnauthorizedAccessException)
        {
            Add(id, subject, Problem(Text.PermissionDenied));
        }
        catch (IOException exception)
        {
            Add(id, subject, Problem(exception.Message));
        }
    }

    private void Add(string id, string subject, Result result) =>
        _findings.Add(new Finding(id, result.State, subject, result.Detail));

    private static bool IsActiveAdministrator(User user) => user is { Role: Role.Administrator, IsEnabled: true };

    private static Result Good(string detail) => new(FindingState.Good, detail);

    private static Result Warning(string detail) => new(FindingState.Warning, detail);

    private static Result Problem(string detail) => new(FindingState.Problem, detail);

    private sealed record Result(FindingState State, string Detail);
}

/// <param name="Id">Stays the same in every language and version, for scripts.</param>
/// <param name="State">How bad it is.</param>
/// <param name="Subject">What was examined.</param>
/// <param name="Detail">What was found, or what to do.</param>
internal sealed record Finding(string Id, FindingState State, string Subject, string Detail);

internal enum FindingState
{
    Good,

    /// <summary>Something is missing, but Secuvara works.</summary>
    Warning,

    /// <summary>Something does not work or is not safe.</summary>
    Problem,
}
