using Secuvara.Application.Users;

namespace Secuvara.Server.Panel.Endpoints;

/// <summary>What people do with their own account.</summary>
internal static class AccountEndpoints
{
    public static void MapOwnAccount(this IEndpointRouteBuilder api)
    {
        var account = api.MapGroup("/account").RequireSession();

        account.MapPut("/preferences", SetPreferencesAsync);
        account.MapPut("/password", ChangePasswordAsync).RequireRateLimiting(PanelRegistration.CredentialsLimit);
        account.MapPost("/mfa", StartMfaAsync).RequireRateLimiting(PanelRegistration.CredentialsLimit);
        account.MapPut("/mfa", ConfirmMfaAsync).RequireRateLimiting(PanelRegistration.CredentialsLimit);
    }

    private static async Task<IResult> SetPreferencesAsync(
        PreferencesRequest request, HttpContext context, OwnAccount account) =>
        await account.SetPreferencesAsync(context.GetAccount(), request.Language, request.Theme)
            ? Results.NoContent()
            : Results.BadRequest(new ApiError("invalid"));

    private static async Task<IResult> ChangePasswordAsync(
        PasswordRequest request,
        HttpContext context,
        OwnAccount account,
        IUserAccounts accounts,
        CancellationToken cancellationToken)
    {
        var error = await account.ChangePasswordAsync(
            context.GetAccount(), request.CurrentPassword, request.NewPassword, cancellationToken);

        await RenewSessionAsync(context, accounts);
        return error.ToResult();
    }

    private static async Task<IResult> StartMfaAsync(
        StartMfaRequest request, HttpContext context, OwnAccount account, IUserAccounts accounts)
    {
        var secret = await account.StartMfaSetupAsync(context.GetAccount(), request.Password);

        if (secret is null)
        {
            return UserError.WrongPassword.ToResult();
        }

        await RenewSessionAsync(context, accounts);

        var label = Uri.EscapeDataString($"Secuvara:{context.GetAccount().Name}@{Environment.MachineName}");
        return Results.Ok(new StartMfaResponse(secret, $"otpauth://totp/{label}?secret={secret}&issuer=Secuvara"));
    }

    private static async Task<IResult> ConfirmMfaAsync(
        ConfirmMfaRequest request,
        HttpContext context,
        OwnAccount account,
        IUserAccounts accounts,
        CancellationToken cancellationToken)
    {
        if (!await account.ConfirmMfaSetupAsync(context.GetAccount(), request.Code, cancellationToken))
        {
            return Results.BadRequest(new ApiError("wrongCode"));
        }

        await RenewSessionAsync(context, accounts);
        return Results.NoContent();
    }

    // These changes end all sessions of the account. The one that made them continues.
    private static async Task RenewSessionAsync(HttpContext context, IUserAccounts accounts) =>
        await context.SignInAsync((await accounts.FindAsync(context.GetAccount().Id))!);

    private sealed record PreferencesRequest(string? Language, string? Theme);

    private sealed record PasswordRequest(string CurrentPassword, string NewPassword);

    private sealed record StartMfaRequest(string Password);

    private sealed record StartMfaResponse(string Secret, string Uri);

    private sealed record ConfirmMfaRequest(string Code);
}
