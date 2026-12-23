using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;

namespace Secuvara.Server.Panel.Endpoints;

internal static class SettingsEndpoints
{
    public static void MapSettings(this IEndpointRouteBuilder api)
    {
        api.MapGet("/settings", GetAsync).Require(Permission.ManageSettings);
        api.MapPut("/settings", ChangeAsync).Require(Permission.ManageSettings);
        api.MapGet("/rules", ListRulesAsync).Require(Permission.ViewIncidents);
        api.MapPut("/rules/{id}", SetRuleEnabledAsync).Require(Permission.ManageSettings);
    }

    private static async Task<IResult> GetAsync(
        SettingsAdministration settings, PanelOptions panel, CancellationToken cancellationToken)
    {
        var (values, version) = await settings.GetAsync(cancellationToken);

        return Results.Ok(new SettingsResponse(
            version,
            [.. SettingDefinition.All.Select(d => new SettingView(d.Key, d.Get(values), d.Allowed))],
            new StartupView(panel.Address, panel.Port, panel.UsesHttps)));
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

    private static async Task<IResult> ListRulesAsync(
        RuleCatalog rules, ISettingsStore settings, CancellationToken cancellationToken, string language = "en")
    {
        var disabled = (await settings.GetAsync(cancellationToken)).Values.DisabledRules;

        return Results.Ok(rules.Rules.OrderBy(rule => rule.Id, StringComparer.Ordinal).Select(rule =>
        {
            var text = rules.Describe(rule.Id, language);
            return new RuleView(
                rule.Id, text.Title, text.Description, rule.Severity, rule.MitreTechniques, !disabled.Contains(rule.Id));
        }));
    }

    private static async Task<IResult> SetRuleEnabledAsync(
        string id,
        RuleRequest request,
        HttpContext context,
        SettingsAdministration settings,
        CancellationToken cancellationToken) =>
        await settings.SetRuleEnabledAsync(context.GetActor(), id, request.IsEnabled, cancellationToken)
            ? Results.NoContent()
            : Results.NotFound();

    private sealed record SettingsResponse(int Version, IReadOnlyList<SettingView> Settings, StartupView Startup);

    private sealed record SettingView(string Key, string Value, string Allowed);

    /// <summary>Shown for information. It can only be changed on the machine itself.</summary>
    private sealed record StartupView(string Address, int Port, bool UsesHttps);

    private sealed record ChangeSettingsRequest(int Version, Dictionary<string, string> Values);

    private sealed record RuleView(
        string Id,
        string Title,
        string Description,
        Severity Severity,
        IReadOnlyList<string> MitreTechniques,
        bool IsEnabled);

    private sealed record RuleRequest(bool IsEnabled);
}
