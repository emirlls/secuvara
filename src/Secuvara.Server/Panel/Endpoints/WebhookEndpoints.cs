using Secuvara.Application.Access;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Notifications;

namespace Secuvara.Server.Panel.Endpoints;

internal static class WebhookEndpoints
{
    public static void MapWebhooks(this IEndpointRouteBuilder api)
    {
        api.MapGet("/webhooks", ListAsync).Require(Permission.ManageSettings);
        api.MapPut("/webhooks", SaveAsync).Require(Permission.ManageSettings);
        api.MapDelete("/webhooks/{name}", RemoveAsync).Require(Permission.ManageSettings);
        api.MapPost("/webhooks/{name}/test", SendTestAsync).Require(Permission.ManageSettings);
    }

    private static async Task<IResult> ListAsync(WebhookAdministration webhooks, CancellationToken cancellationToken) =>
        Results.Ok((await webhooks.ListAsync(cancellationToken)).Select(webhook => new WebhookRow(
            webhook.Name,
            webhook.Kind,
            webhook.Host,
            webhook.Language,
            webhook.ImmediateFrom,
            webhook.Detail,
            webhook.LastSentAtUtc,
            webhook.Failure,
            webhook.FailureDetail)));

    private static async Task<IResult> SaveAsync(
        WebhookValues request, HttpContext context, WebhookAdministration webhooks, CancellationToken cancellationToken) =>
        await webhooks.SaveAsync(context.GetActor(), request, cancellationToken) switch
        {
            WebhookError.None => Results.NoContent(),
            WebhookError.InvalidName => Results.BadRequest(new ApiError("invalidWebhookName")),
            WebhookError.InvalidAddress => Results.BadRequest(new ApiError("invalidWebhookAddress")),
            WebhookError.TooMany => Results.BadRequest(new ApiError("tooManyWebhooks")),
            _ => Results.BadRequest(new ApiError("invalid")),
        };

    private static async Task<IResult> RemoveAsync(
        string name, HttpContext context, WebhookAdministration webhooks, CancellationToken cancellationToken) =>
        await webhooks.RemoveAsync(context.GetActor(), name, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private static async Task<IResult> SendTestAsync(
        string name, WebhookAdministration webhooks, CancellationToken cancellationToken) =>
        await webhooks.SendTestAsync(name, cancellationToken) is { } result
            ? Results.Ok(new TestResponse(result.Failure?.Code, result.Failure?.Detail))
            : Results.NotFound();

    /// <param name="Host">The part of the address that is not secret.</param>
    /// <param name="Failure">Null when the last attempt worked, or there was none.</param>
    private sealed record WebhookRow(
        string Name,
        WebhookKind Kind,
        string Host,
        string Language,
        Severity ImmediateFrom,
        DetailLevel Detail,
        DateTimeOffset? LastSentAt,
        WebhookFailureCode? Failure,
        string? FailureDetail);

    /// <param name="Failure">Null when the other side accepted the message.</param>
    private sealed record TestResponse(WebhookFailureCode? Failure, string? Detail);
}
