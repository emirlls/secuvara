using Secuvara.Application.Access;
using Secuvara.Application.Blocking;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Panel.Endpoints;

/// <summary>The addresses that the machines refuse.</summary>
internal static class BlockEndpoints
{
    public static void MapBlocks(this IEndpointRouteBuilder api)
    {
        api.MapGet("/blocks", ListAsync).Require(Permission.ViewIncidents);
        api.MapPost("/blocks", AddAsync).Require(Permission.BlockAddresses);
        api.MapDelete("/blocks/{address}", RemoveAsync).Require(Permission.BlockAddresses);
    }

    private static async Task<IResult> ListAsync(
        AddressBlocks blocks, SensorDirectory sensors, ISettingsStore settings, CancellationToken cancellationToken) =>
        Results.Ok(new BlockList(
            (await settings.GetAsync(cancellationToken)).Values.BlocksAutomatically,
            [
                .. sensors.GetMachines().Select(machine => new MachineRow(
                    machine.Name, machine.Status.State, machine.Status.Blocking?.State ?? BlockingState.NotAllowed)),
            ],
            [
                .. (await blocks.ListActiveAsync(cancellationToken)).Select(block => new BlockRow(
                    block.Address,
                    block.IncidentId,
                    block.CreatedBy,
                    block.CreatedAtUtc,
                    block.ExpiresAtUtc,
                    blocks.FindMachines(block))),
            ]));

    private static async Task<IResult> AddAsync(
        BlockRequest request, HttpContext context, AddressBlocks blocks, CancellationToken cancellationToken)
    {
        // A larger number would not fit into a duration.
        var hours = Math.Clamp(request.Hours, 0, (int)AddressBlocks.MaxDuration.TotalHours + 1);

        return await blocks.AddAsync(
            context.GetActor(),
            request.Address,
            TimeSpan.FromHours(hours),
            request.IncidentId,
            context.Connection.RemoteIpAddress,
            cancellationToken) switch
        {
            BlockError.None => Results.NoContent(),
            BlockError.InvalidAddress => Results.BadRequest(new ApiError("invalidBlockAddress")),
            BlockError.InvalidDuration => Results.BadRequest(new ApiError("invalidBlockDuration")),
            BlockError.Internal => Results.BadRequest(new ApiError("blockInternal")),
            BlockError.Own => Results.BadRequest(new ApiError("blockOwn")),
            BlockError.Trusted => Results.BadRequest(new ApiError("blockTrusted")),
            _ => Results.BadRequest(new ApiError("tooManyBlocks")),
        };
    }

    private static async Task<IResult> RemoveAsync(
        string address, HttpContext context, AddressBlocks blocks, CancellationToken cancellationToken) =>
        await blocks.RemoveAsync(context.GetActor(), address, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private sealed record BlockRequest(string Address, int Hours, long? IncidentId);

    private sealed record BlockList(
        bool IsAutomatic, IReadOnlyList<MachineRow> Machines, IReadOnlyList<BlockRow> Blocks);

    private sealed record MachineRow(string Name, SensorState Sensor, BlockingState State);

    /// <param name="Machines">The machines that refuse the address right now.</param>
    private sealed record BlockRow(
        string Address,
        long? IncidentId,
        string CreatedBy,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt,
        IReadOnlyList<string> Machines);
}
