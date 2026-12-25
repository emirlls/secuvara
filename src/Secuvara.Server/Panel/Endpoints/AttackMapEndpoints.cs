using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Domain.Detection;

namespace Secuvara.Server.Panel.Endpoints;

internal static class AttackMapEndpoints
{
    private const int DefaultDays = 30;

    public static void MapAttackMap(this IEndpointRouteBuilder api)
    {
        api.MapGet("/attack-map", GetAsync).Require(Permission.ViewIncidents);
    }

    private static async Task<IResult> GetAsync(
        AttackMap map,
        RuleCatalog rules,
        CancellationToken cancellationToken,
        int days = DefaultDays,
        string language = "en")
    {
        if (days is < 1 or > AttackMap.MaxDays)
        {
            return Results.BadRequest(new ApiError("invalid"));
        }

        var tactics = await map.CreateAsync(days, cancellationToken);

        return Results.Ok(new AttackMapResponse(
            AttackTechniques.Version,
            [
                .. tactics.Select(mapped => new TacticView(
                    mapped.Tactic,
                    [.. mapped.Techniques.Select(technique => ToView(technique, rules, language))])),
            ]));
    }

    private static TechniqueView ToView(MappedTechnique mapped, RuleCatalog rules, string language) => new(
        mapped.Technique.Id,
        mapped.Technique.Name,
        [
            .. mapped.Rules.Select(status => new TechniqueRule(
                status.Rule.Id, rules.Describe(status.Rule.Id, language).Title, status.IsEnabled)),
        ],
        mapped.Incidents);

    /// <param name="Version">The version of ATT&amp;CK for Enterprise.</param>
    /// <param name="Tactics">All of them, in the order of the matrix.</param>
    private sealed record AttackMapResponse(string Version, IReadOnlyList<TacticView> Tactics);

    private sealed record TacticView(AttackTactic Tactic, IReadOnlyList<TechniqueView> Techniques);

    private sealed record TechniqueView(string Id, string Name, IReadOnlyList<TechniqueRule> Rules, int Incidents);

    private sealed record TechniqueRule(string Id, string Title, bool IsEnabled);
}
