using Secuvara.Application.Access;
using Secuvara.Application.Mail;

namespace Secuvara.Server.Panel.Endpoints;

internal static class MailEndpoints
{
    public static void MapMail(this IEndpointRouteBuilder api)
    {
        api.MapGet("/mail", GetAsync).Require(Permission.ManageSettings);
        api.MapPut("/mail/password", SetPasswordAsync).Require(Permission.ManageSettings);
        api.MapDelete("/mail/password", RemovePasswordAsync).Require(Permission.ManageSettings);
        api.MapPost("/mail/test", SendTestAsync).Require(Permission.ManageSettings);
        api.MapPut("/mail/recipients", SaveRecipientAsync).Require(Permission.ManageSettings);
        api.MapDelete("/mail/recipients/{address}", RemoveRecipientAsync).Require(Permission.ManageSettings);
        api.MapPost("/mail/messages/{id:guid}/retry", RetryAsync).Require(Permission.ManageSettings);
    }

    private static async Task<IResult> GetAsync(
        MailAdministration mail, RecipientAdministration recipients, CancellationToken cancellationToken)
    {
        var status = await mail.GetStatusAsync(cancellationToken);

        return Results.Ok(new MailResponse(
            status.IsConfigured,
            status.HasPassword,
            status.IsEncrypted,
            [
                .. (await recipients.ListAsync(cancellationToken)).Select(r =>
                    new RecipientValues(r.Address, r.Name, r.Language, r.ImmediateFrom, r.Digest, r.Detail)),
            ],
            await mail.ListMailsAsync(cancellationToken)));
    }

    private static async Task<IResult> SetPasswordAsync(
        PasswordRequest request, HttpContext context, MailAdministration mail, CancellationToken cancellationToken) =>
        await mail.SetPasswordAsync(context.GetActor(), request.Password, cancellationToken)
            ? Results.NoContent()
            : Results.BadRequest(new ApiError("mailPassword"));

    private static async Task<IResult> RemovePasswordAsync(
        HttpContext context, MailAdministration mail, CancellationToken cancellationToken)
    {
        await mail.RemovePasswordAsync(context.GetActor(), cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> SendTestAsync(
        TestRequest request, MailAdministration mail, CancellationToken cancellationToken, string language = "en")
    {
        var result = await mail.SendTestAsync(request.Address, language, cancellationToken);

        return result.Status switch
        {
            TestStatus.InvalidAddress => Results.BadRequest(new ApiError("invalidAddress")),
            TestStatus.NotConfigured => Results.BadRequest(new ApiError("mailNotConfigured")),
            _ => Results.Ok(new TestResponse(result.Failure?.Code, result.Failure?.Detail)),
        };
    }

    private static async Task<IResult> SaveRecipientAsync(
        RecipientValues request,
        HttpContext context,
        RecipientAdministration recipients,
        CancellationToken cancellationToken) =>
        await recipients.SaveAsync(context.GetActor(), request, cancellationToken) switch
        {
            RecipientError.None => Results.NoContent(),
            RecipientError.InvalidAddress => Results.BadRequest(new ApiError("invalidAddress")),
            RecipientError.TooMany => Results.BadRequest(new ApiError("tooManyRecipients")),
            _ => Results.BadRequest(new ApiError("invalid")),
        };

    private static async Task<IResult> RemoveRecipientAsync(
        string address, HttpContext context, RecipientAdministration recipients, CancellationToken cancellationToken) =>
        await recipients.RemoveAsync(context.GetActor(), address, cancellationToken)
            ? Results.NoContent()
            : Results.NotFound();

    private static async Task<IResult> RetryAsync(Guid id, MailAdministration mail, CancellationToken cancellationToken) =>
        await mail.RetryAsync(id, cancellationToken) ? Results.NoContent() : Results.NotFound();

    private sealed record MailResponse(
        bool IsConfigured,
        bool HasPassword,
        bool IsEncrypted,
        IReadOnlyList<RecipientValues> Recipients,
        IReadOnlyList<MailSummary> Mails);

    private sealed record PasswordRequest(string Password);

    private sealed record TestRequest(string Address);

    /// <param name="Failure">Null when the mail server accepted the mail.</param>
    private sealed record TestResponse(MailFailureCode? Failure, string? Detail);
}
