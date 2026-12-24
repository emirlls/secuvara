using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Domain.Detection;

namespace Secuvara.Server.Panel.Endpoints;

internal static class RuleEndpoints
{
    public static void MapRules(this IEndpointRouteBuilder api)
    {
        api.MapGet("/rules", ListAsync).Require(Permission.ViewIncidents);
        api.MapPut("/rules/{id}", SetEnabledAsync).Require(Permission.ManageSettings);
        api.MapPut("/rules/{id}/threshold", SetThresholdAsync).Require(Permission.ManageSettings);
        api.MapDelete("/rules/{id}/threshold", ResetThresholdAsync).Require(Permission.ManageSettings);
        api.MapGet("/rules/exceptions", ListExceptionsAsync).Require(Permission.ManageExceptions);
        api.MapPost("/rules/exceptions", AddExceptionAsync).Require(Permission.ManageExceptions);
        api.MapDelete("/rules/exceptions/{id}", RemoveExceptionAsync).Require(Permission.ManageExceptions);
    }

    private static async Task<IResult> ListAsync(
        RuleAdministration administration,
        RuleCatalog catalog,
        CancellationToken cancellationToken,
        string language = "en") =>
        Results.Ok((await administration.ListAsync(cancellationToken)).Select(status =>
        {
            var rule = status.Rule;
            var text = catalog.Describe(rule.Id, language);

            return new RuleView(
                rule.Id,
                text.Title,
                text.Description,
                rule.Severity,
                rule.MitreTechniques,
                status.IsEnabled,
                status.Threshold,
                rule.Condition.Threshold,
                status.Exceptions);
        }));

    private static async Task<IResult> SetEnabledAsync(
        string id,
        RuleRequest request,
        HttpContext context,
        RuleAdministration administration,
        CancellationToken cancellationToken) =>
        ToResult(await administration.SetEnabledAsync(context.GetActor(), id, request.IsEnabled, cancellationToken));

    private static async Task<IResult> SetThresholdAsync(
        string id,
        ThresholdRequest request,
        HttpContext context,
        RuleAdministration administration,
        CancellationToken cancellationToken) =>
        ToResult(await administration.SetThresholdAsync(
            context.GetActor(), id, new RuleThreshold(request.Count, request.Minutes), cancellationToken));

    private static async Task<IResult> ResetThresholdAsync(
        string id, HttpContext context, RuleAdministration administration, CancellationToken cancellationToken) =>
        ToResult(await administration.SetThresholdAsync(context.GetActor(), id, threshold: null, cancellationToken));

    private static async Task<IResult> ListExceptionsAsync(
        RuleAdministration administration, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        return Results.Ok((await administration.ListExceptionsAsync(cancellationToken)).Select(exception =>
            new ExceptionView(
                exception.Id,
                exception.RuleId,
                exception.Source,
                exception.User,
                exception.Target,
                exception.Reason,
                exception.CreatedBy,
                exception.CreatedAtUtc,
                exception.ExpiresAtUtc,
                exception.IsActiveAt(now))));
    }

    private static async Task<IResult> AddExceptionAsync(
        ExceptionRequest request,
        HttpContext context,
        RuleAdministration administration,
        CancellationToken cancellationToken) =>
        ToResult(await administration.AddExceptionAsync(
            context.GetActor(),
            new ExceptionValues(
                request.RuleId, request.Source, request.User, request.Target, request.Reason, request.ExpiresAt),
            cancellationToken));

    private static async Task<IResult> RemoveExceptionAsync(
        int id, HttpContext context, RuleAdministration administration, CancellationToken cancellationToken) =>
        ToResult(await administration.RemoveExceptionAsync(context.GetActor(), id, cancellationToken));

    private static IResult ToResult(RuleChange change) => change switch
    {
        RuleChange.Saved => Results.NoContent(),
        RuleChange.NotFound => Results.NotFound(),
        RuleChange.InvalidThreshold => Results.BadRequest(new ApiError("invalidThreshold")),
        RuleChange.NothingExcepted => Results.BadRequest(new ApiError("nothingExcepted")),
        RuleChange.InvalidSource => Results.BadRequest(new ApiError("invalidExceptionSource")),
        RuleChange.InvalidTarget => Results.BadRequest(new ApiError("invalidTarget")),
        RuleChange.NoReason => Results.BadRequest(new ApiError("noReason")),
        RuleChange.AlreadyExpired => Results.BadRequest(new ApiError("alreadyExpired")),
        RuleChange.TooManyExceptions => Results.BadRequest(new ApiError("tooManyExceptions")),
        _ => Results.BadRequest(new ApiError("invalid")),
    };

    /// <param name="Id">Such as AUTH-001.</param>
    /// <param name="Title">What the rule finds.</param>
    /// <param name="Description">What that means.</param>
    /// <param name="Severity">How serious it is.</param>
    /// <param name="MitreTechniques">What MITRE ATT&amp;CK calls it.</param>
    /// <param name="IsEnabled">Whether it reports anything.</param>
    /// <param name="Threshold">The threshold that applies, or null for a rule that does not count.</param>
    /// <param name="OriginalThreshold">The threshold that comes with the rule.</param>
    /// <param name="Exceptions">The number of exceptions that apply now.</param>
    private sealed record RuleView(
        string Id,
        string Title,
        string Description,
        Severity Severity,
        IReadOnlyList<string> MitreTechniques,
        bool IsEnabled,
        RuleThreshold? Threshold,
        RuleThreshold? OriginalThreshold,
        int Exceptions);

    private sealed record RuleRequest(bool IsEnabled);

    private sealed record ThresholdRequest(int Count, int Minutes);

    private sealed record ExceptionRequest(
        string RuleId,
        string Reason,
        string? Source = null,
        string? User = null,
        string? Target = null,
        DateTimeOffset? ExpiresAt = null);

    private sealed record ExceptionView(
        int Id,
        string RuleId,
        string? Source,
        string? User,
        string? Target,
        string Reason,
        string CreatedBy,
        DateTimeOffset CreatedAt,
        DateTimeOffset? ExpiresAt,
        bool IsActive);
}
