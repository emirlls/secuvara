using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Secuvara.Application.Access;
using Secuvara.Application.Users;

namespace Secuvara.Server.Panel;

/// <summary>Sessions in a cookie. Every request checks the account again.</summary>
internal static class PanelAuthentication
{
    private const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    private const string StampClaim = "stamp";

    private static readonly object s_accountKey = new();

    public static void AddPanelAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication(Scheme).AddCookie(options =>
        {
            options.Cookie.Name = "secuvara";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);

            // An open panel refreshes itself, which would otherwise keep the session alive forever.
            options.SlidingExpiration = false;
            options.Events.OnValidatePrincipal = ValidateAsync;
            options.Events.OnRedirectToLogin = context => Respond(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => Respond(context, StatusCodes.Status403Forbidden);
        });

        var authorization = services.AddAuthorizationBuilder()
            // Applies to every endpoint that says nothing about access, so forgetting it is safe.
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAssertion(_ => false).Build());

        foreach (var permission in Enum.GetValues<Permission>())
        {
            authorization.AddPolicy(PolicyName(permission), policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.Resource is HttpContext http
                    && http.GetAccount() is { MustSetUpMfa: false } account
                    && RolePermissions.Allows(account.Role, permission)));
        }

        authorization.SetDefaultPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
    }

    public static TBuilder Require<TBuilder>(this TBuilder endpoint, Permission permission)
        where TBuilder : IEndpointConventionBuilder => endpoint.RequireAuthorization(PolicyName(permission));

    /// <summary>Allows everybody with a session, even before the second factor was set up.</summary>
    public static TBuilder RequireSession<TBuilder>(this TBuilder endpoint)
        where TBuilder : IEndpointConventionBuilder => endpoint.RequireAuthorization();

    public static string PolicyName(Permission permission) => $"permission:{permission}";

    /// <summary>The account of the session. Only for endpoints that require one.</summary>
    public static UserAccount GetAccount(this HttpContext context) => (UserAccount)context.Items[s_accountKey]!;

    public static UserAccount? FindAccount(this HttpContext context) => context.Items[s_accountKey] as UserAccount;

    public static Actor GetActor(this HttpContext context) => new(context.GetAccount().Name);

    public static Task SignInAsync(this HttpContext context, UserAccount account)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
                new Claim(StampClaim, account.SessionStamp),
            ],
            Scheme);

        context.Items[s_accountKey] = account;
        return context.SignInAsync(Scheme, new ClaimsPrincipal(identity));
    }

    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var accounts = context.HttpContext.RequestServices.GetRequiredService<IUserAccounts>();
        var id = Guid.Parse(context.Principal!.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var account = await accounts.FindAsync(id);

        if (account is not { IsEnabled: true } || account.SessionStamp != context.Principal!.FindFirstValue(StampClaim))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(Scheme);
            return;
        }

        context.HttpContext.Items[s_accountKey] = account;
    }

    private static Task Respond(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
