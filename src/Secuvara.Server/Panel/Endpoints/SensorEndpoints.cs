using Secuvara.Application.Access;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Sensors;
using Secuvara.Server.Devices;
using Secuvara.Server.Sensors;

namespace Secuvara.Server.Panel.Endpoints;

/// <summary>What Secuvara can see, and which machines may report.</summary>
internal static class SensorEndpoints
{
    public static void MapSensors(this IEndpointRouteBuilder api)
    {
        api.MapGet("/coverage", (SensorDirectory directory, JoinCodes codes, DeviceDirectory devices) =>
                ToCoverage(directory, codes, devices))
            .Require(Permission.ViewIncidents);
        api.MapPost("/sensors/join-codes", CreateCode).Require(Permission.ManageSensors);
        api.MapDelete("/sensors/{id:long}", RevokeAsync).Require(Permission.ManageSensors);
    }

    public static CoverageResponse ToCoverage(
        SensorDirectory directory, JoinCodes codes, DeviceDirectory devices) => new(
        [.. directory.GetMachines().Select(ToView)],
        codes.IsListening,
        [.. devices.GetDevices().Select(d => new DeviceView(d.Name, d.Address, d.LastMessageAtUtc, devices.IsListening))]);

    private static IResult CreateCode(JoinCodeRequest request, HttpContext context, JoinCodes codes)
    {
        var result = codes.Create(context.GetActor(), request.Name);

        return result.Error switch
        {
            JoinCodeError.None => Results.Ok(new JoinCodeResponse(
                result.Code!, codes.Port, (int)SensorInvitations.Lifetime.TotalMinutes)),
            JoinCodeError.NotListening => Results.Conflict(new ApiError("notListening")),
            JoinCodeError.NameTaken => Results.Conflict(new ApiError("nameTaken")),
            _ => Results.BadRequest(new ApiError("invalidSensorName")),
        };
    }

    private static async Task<IResult> RevokeAsync(
        long id, HttpContext context, SensorAdministration sensors, CancellationToken cancellationToken) =>
        await sensors.RevokeAsync(context.GetActor(), id, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static MachineView ToView(WatchedMachine machine) => new(
        machine.Id,
        machine.Name,
        machine.IsLocal,
        machine.Status.State,
        machine.Status.Version?.ToString(),
        machine.Status.LastSeenAtUtc,
        machine.Status.IsClockWrong ? (int)machine.Status.ClockDifference.TotalSeconds : null,
        ToSources(machine.Status));

    // What a lost sensor said about its sources no longer means anything.
    private static IReadOnlyList<SourceView> ToSources(SensorStatus status) =>
        status.State == SensorState.Connected
            ? [.. status.Sources.Select(source => new SourceView(source.Name, source.State))]
            : [];

    /// <param name="Machines">The machine of the server first.</param>
    /// <param name="IsListening">Whether other machines can join.</param>
    /// <param name="Devices">Routers and firewalls that may send messages.</param>
    internal sealed record CoverageResponse(
        IReadOnlyList<MachineView> Machines, bool IsListening, IReadOnlyList<DeviceView> Devices);

    /// <param name="Name">What it is called in incidents.</param>
    /// <param name="Address">Where its messages come from.</param>
    /// <param name="LastMessageAt">Null when it has not sent anything since the server started.</param>
    /// <param name="CanArrive">Whether the server could open the port.</param>
    internal sealed record DeviceView(string Name, string Address, DateTimeOffset? LastMessageAt, bool CanArrive);

    /// <param name="ClockDifference">By how many seconds its clock is wrong. Null when it is right.</param>
    internal sealed record MachineView(
        long Id,
        string Name,
        bool IsLocal,
        SensorState Sensor,
        string? Version,
        DateTimeOffset? LastSeenAt,
        int? ClockDifference,
        IReadOnlyList<SourceView> Sources);

    internal sealed record SourceView(string Name, SourceState State);

    private sealed record JoinCodeRequest(string Name);

    private sealed record JoinCodeResponse(string Code, int Port, int ValidMinutes);
}
