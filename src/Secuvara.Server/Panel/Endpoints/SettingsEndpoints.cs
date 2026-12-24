using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Settings;
using Secuvara.Contracts.Startup;

namespace Secuvara.Server.Panel.Endpoints;

internal static class SettingsEndpoints
{
    public static void MapSettings(this IEndpointRouteBuilder api)
    {
        api.MapGet("/settings", GetAsync).Require(Permission.ManageSettings);
        api.MapPut("/settings", ChangeAsync).Require(Permission.ManageSettings);
    }

    private static async Task<IResult> GetAsync(
        SettingsAdministration settings, StorageLimit storage, PanelOptions panel, CancellationToken cancellationToken)
    {
        var (values, version) = await settings.GetAsync(cancellationToken);

        var use = await storage.GetUseAsync(cancellationToken);

        return Results.Ok(new SettingsResponse(
            version,
            [.. SettingDefinition.All.Select(d => new SettingView(d.Key, d.Get(values), d.Allowed))],
            new StartupView(panel.Address, panel.Port, panel.UsesHttps),
            use));
    }

    private static async Task<IResult> ChangeAsync(
        ChangeSettingsRequest request,
        HttpContext context,
        SettingsAdministration settings,
        CancellationToken cancellationToken)
    {
        var change = await settings.ChangeAsync(
            context.GetActor(), request.Values, request.Version, cancellationToken);

        return change.Status switch
        {
            SettingsChangeStatus.Saved => Results.NoContent(),
            SettingsChangeStatus.Conflict =>
                Results.Json(new ApiError("conflict"), statusCode: StatusCodes.Status409Conflict),
            _ => Results.BadRequest(new ApiError("invalid")),
        };
    }

    private sealed record SettingsResponse(
        int Version, IReadOnlyList<SettingView> Settings, StartupView Startup, StorageUse Storage);

    private sealed record SettingView(string Key, string Value, string Allowed);

    /// <summary>Shown for information. It can only be changed on the machine itself.</summary>
    private sealed record StartupView(string Address, int Port, bool UsesHttps);

    private sealed record ChangeSettingsRequest(int Version, Dictionary<string, string> Values);
}
