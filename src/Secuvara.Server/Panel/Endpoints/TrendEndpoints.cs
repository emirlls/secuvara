using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Trends;
using Secuvara.Domain.Detection;

namespace Secuvara.Server.Panel.Endpoints;

internal static class TrendEndpoints
{
    private const int DefaultDays = 30;

    public static void MapTrends(this IEndpointRouteBuilder api)
    {
        api.MapGet("/trends", GetAsync).Require(Permission.ViewIncidents);
    }

    /// <param name="timeZone">The IANA name of the zone of the reader, or null for that of the server.</param>
    private static async Task<IResult> GetAsync(
        TrendReports trends,
        RuleCatalog rules,
        TimeProvider timeProvider,
        CancellationToken cancellationToken,
        int days = DefaultDays,
        string? timeZone = null,
        string language = "en")
    {
        var zone = timeProvider.LocalTimeZone;

        if (days is < 1 or > TrendReports.MaxDays
            || (timeZone is not null && !TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out zone)))
        {
            return Results.BadRequest(new ApiError("invalid"));
        }

        var (report, isComparable) = await trends.CreateAsync(days, zone, cancellationToken);

        return Results.Ok(new TrendsResponse(
            report.Days,
            report.Incidents,
            isComparable ? report.PreviousIncidents : null,
            report.Inside,
            report.FalseAlarms,
            report.AuthorizedTests,
            report.SourceCount,
            report.Stages,
            [.. report.Rules.Select(rule => rule with { Name = rules.Describe(rule.Name, language).Title })],
            report.Sources,
            report.Hosts));
    }

    /// <param name="PreviousIncidents">Null when the incidents of the days before are no longer stored.</param>
    private sealed record TrendsResponse(
        IReadOnlyList<DayCount> Days,
        int Incidents,
        int? PreviousIncidents,
        int Inside,
        int FalseAlarms,
        int AuthorizedTests,
        int SourceCount,
        IReadOnlyDictionary<AttackStage, int> Stages,
        IReadOnlyList<NamedCount> Rules,
        IReadOnlyList<NamedCount> Sources,
        IReadOnlyList<NamedCount> Hosts);
}
