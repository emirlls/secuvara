using Microsoft.AspNetCore.Authentication;
using Secuvara.Application.Access;
using Secuvara.Application.Reports;
using Secuvara.Application.Settings;
using Secuvara.Application.Users;

namespace Secuvara.Server.Panel.Endpoints;

internal static class SessionEndpoints
{
    public static void MapSession(this IEndpointRouteBuilder api)
    {
        api.MapGet("/session", GetAsync).AllowAnonymous();
        api.MapPost("/session", SignInAsync).AllowAnonymous().RequireRateLimiting(PanelRegistration.CredentialsLimit);
        api.MapDelete("/session", (HttpContext context) => context.SignOutAsync()).RequireSession();
        api.MapPost("/setup", SetUpAsync).AllowAnonymous().RequireRateLimiting(PanelRegistration.CredentialsLimit);
    }

    private static async Task<IResult> GetAsync(
        HttpContext context,
        IUserAccounts accounts,
        ISettingsStore settings,
        Edition edition,
        CancellationToken cancellationToken)
    {
        var defaults = (await settings.GetAsync(cancellationToken)).Values;

        if (context.FindAccount() is not { } account)
        {
            var state = await accounts.AnyAsync(cancellationToken) ? "signedOut" : "setupRequired";
            return Results.Ok(new SessionResponse(state, defaults.Language, defaults.Theme, edition.IsDemo, null));
        }

        return Results.Ok(new SessionResponse(
            account.MustSetUpMfa ? "mfaSetupRequired" : "signedIn",
            account.Language ?? defaults.Language,
            account.Theme ?? defaults.Theme,
            edition.IsDemo,
            new SessionUser(
                account.Id,
                account.Name,
                account.Role,
                account.IsMfaEnabled,
                account.Language,
                account.Theme,
                RolePermissions.Of(account.Role))));
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request, HttpContext context, SignIn signIn, CancellationToken cancellationToken)
    {
        var result = await signIn.ExecuteAsync(request.Name, request.Password, request.Code, cancellationToken);

        if (result.Account is not { } account)
        {
            return Results.Json(new ApiError(result.Status switch
            {
                SignInStatus.CodeRequired => "codeRequired",
                SignInStatus.WrongCode => "wrongCode",
                _ => "signInRefused",
            }), statusCode: StatusCodes.Status401Unauthorized);
        }

        await context.SignInAsync(account);
        return Results.NoContent();
    }

    private static async Task<IResult> SetUpAsync(
        SetUpRequest request,
        HttpContext context,
        UserAdministration administration,
        IUserAccounts accounts,
        CancellationToken cancellationToken)
    {
        var error = await administration.SetUpAsync(
            request.SetupCode, request.Name, request.Password, cancellationToken);

        if (error is null)
        {
            return Results.BadRequest(new ApiError("wrongSetupCode"));
        }

        if (error != UserError.None)
        {
            return error.Value.ToResult();
        }

        await context.SignInAsync((await accounts.FindByNameAsync(request.Name))!);
        return Results.NoContent();
    }

    private sealed record SignInRequest(string Name, string Password, string? Code = null);

    private sealed record SetUpRequest(string SetupCode, string Name, string Password);

    /// <param name="State">setupRequired, signedOut, mfaSetupRequired or signedIn.</param>
    /// <param name="Language">The language to show.</param>
    /// <param name="Theme">The theme to show.</param>
    /// <param name="User">Null without a session.</param>
    /// <param name="IsDemo">Whether everything the panel shows is invented.</param>
    private sealed record SessionResponse(
        string State, string Language, string Theme, bool IsDemo, SessionUser? User);

    private sealed record SessionUser(
        Guid Id,
        string Name,
        UserRole Role,
        bool IsMfaEnabled,
        string? Language,
        string? Theme,
        IReadOnlyList<Permission> Permissions);
}
