using Secuvara.Application.Access;
using Secuvara.Application.Network;
using Secuvara.Domain.Network;

namespace Secuvara.Server.Panel.Endpoints;

internal static class NetworkEndpoints
{
    public static void MapNetwork(this IEndpointRouteBuilder api)
    {
        api.MapGet("/network", GetAsync).Require(Permission.ViewIncidents);
        api.MapPut("/network/approvals", ApproveAsync).Require(Permission.ApproveGateways);
        api.MapDelete("/network/approvals/{address}/{mac}", RevokeAsync).Require(Permission.ApproveGateways);
    }

    private static async Task<IResult> GetAsync(NetworkMonitor network, CancellationToken cancellationToken)
    {
        var overview = await network.GetAsync(cancellationToken);

        return Results.Ok(new NetworkResponse(
            [
                .. overview.Devices.Select(status => new DeviceView(
                    status.Device.Interface,
                    status.Device.Address,
                    status.Device.Mac,
                    status.Device.PreviousMac,
                    status.State,
                    status.Device.FirstSeenAtUtc,
                    status.Device.LastSeenAtUtc,
                    status.Device.ChangedAtUtc)),
            ],
            [
                .. overview.Approvals.Select(approval => new ApprovalView(
                    approval.Address, approval.Mac, approval.ApprovedBy, approval.ApprovedAtUtc)),
            ]));
    }

    private static async Task<IResult> ApproveAsync(
        ApprovalRequest request, HttpContext context, NetworkMonitor network, CancellationToken cancellationToken) =>
        ToResult(await network.ApproveAsync(context.GetActor(), request.Address, request.Mac, cancellationToken));

    private static async Task<IResult> RevokeAsync(
        string address, string mac, HttpContext context, NetworkMonitor network, CancellationToken cancellationToken) =>
        ToResult(await network.RevokeAsync(context.GetActor(), address, mac, cancellationToken));

    private static IResult ToResult(ApprovalResult result) => result switch
    {
        ApprovalResult.Saved => Results.NoContent(),
        ApprovalResult.InvalidMac => Results.BadRequest(new ApiError("invalidMac")),
        _ => Results.NotFound(),
    };

    private sealed record NetworkResponse(IReadOnlyList<DeviceView> Devices, IReadOnlyList<ApprovalView> Approvals);

    /// <param name="State">Null for a device that is not a gateway.</param>
    private sealed record DeviceView(
        string Interface,
        string Address,
        string Mac,
        string? PreviousMac,
        GatewayState? State,
        DateTimeOffset FirstSeenAt,
        DateTimeOffset LastSeenAt,
        DateTimeOffset? ChangedAt);

    private sealed record ApprovalView(string Address, string Mac, string ApprovedBy, DateTimeOffset ApprovedAt);

    private sealed record ApprovalRequest(string Address, string Mac);
}
