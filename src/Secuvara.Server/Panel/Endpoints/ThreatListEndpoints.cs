using Secuvara.Application.Access;
using Secuvara.Application.Threats;
using Secuvara.Domain.Detection;

namespace Secuvara.Server.Panel.Endpoints;

internal static class ThreatListEndpoints
{
    public static void MapThreatLists(this IEndpointRouteBuilder api)
    {
        api.MapGet("/threat-lists", ListAsync).Require(Permission.ManageSettings);
        api.MapPut("/threat-lists", SaveAsync).Require(Permission.ManageSettings);
        api.MapDelete("/threat-lists/{name}", RemoveAsync).Require(Permission.ManageSettings);
        api.MapPost("/threat-lists/{name}/update", UpdateAsync).Require(Permission.ManageSettings);
    }

    private static async Task<IResult> ListAsync(ThreatListAdministration lists, CancellationToken cancellationToken) =>
        Results.Ok((await lists.ListAsync(cancellationToken)).Select(ToRow));

    private static async Task<IResult> SaveAsync(
        ThreatListRequest request, HttpContext context, ThreatListAdministration lists, CancellationToken cancellationToken)
    {
        var (error, saved) = await lists.SaveAsync(context.GetActor(), request.Name, request.Address, cancellationToken);

        return error switch
        {
            ThreatListError.None => Results.Ok(ToRow(saved!)),
            ThreatListError.InvalidName => Results.BadRequest(new ApiError("invalidWebhookName")),
            ThreatListError.InvalidAddress => Results.BadRequest(new ApiError("invalidWebhookAddress")),
            _ => Results.BadRequest(new ApiError("tooManyThreatLists")),
        };
    }

    private static async Task<IResult> RemoveAsync(
        string name, HttpContext context, ThreatListAdministration lists, CancellationToken cancellationToken) =>
        await lists.RemoveAsync(context.GetActor(), name, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static async Task<IResult> UpdateAsync(
        string name, ThreatListAdministration lists, CancellationToken cancellationToken) =>
        await lists.UpdateAsync(name, cancellationToken) is { } list ? Results.Ok(ToRow(list)) : Results.NotFound();

    private static ThreatListRow ToRow(ThreatList list) => new(
        list.Name,
        ThreatListAdministration.ToPublicAddress(list),
        list.Entries,
        list.UpdatedAtUtc,
        list.Failure,
        list.FailureDetail);

    private sealed record ThreatListRequest(string Name, string Address);

    /// <param name="Address">Without its query, which may contain a key.</param>
    /// <param name="UpdatedAt">When the copy in use was downloaded, or null when there is none.</param>
    /// <param name="Failure">Null when the last download worked.</param>
    private sealed record ThreatListRow(
        string Name,
        string Address,
        int Entries,
        DateTimeOffset? UpdatedAt,
        ThreatListFailureCode? Failure,
        string? FailureDetail);
}
