using Secuvara.Application.Access;
using Secuvara.Application.Users;

namespace Secuvara.Server.Panel.Endpoints;

internal static class UserEndpoints
{
    public static void MapUsers(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").Require(Permission.ManageUsers);

        users.MapGet("/", ListAsync);
        users.MapPost("/", CreateAsync);
        users.MapPut("/{id:guid}/role", SetRoleAsync);
        users.MapPut("/{id:guid}/enabled", SetEnabledAsync);
        users.MapDelete("/{id:guid}/mfa", ResetMfaAsync);
    }

    private static async Task<IResult> ListAsync(
        UserAdministration administration, CancellationToken cancellationToken) =>
        Results.Ok((await administration.ListAsync(cancellationToken)).Select(user =>
            new UserView(user.Id, user.Name, user.Role, user.IsEnabled, user.IsMfaEnabled)));

    private static async Task<IResult> CreateAsync(
        CreateUserRequest request,
        HttpContext context,
        UserAdministration administration,
        CancellationToken cancellationToken) =>
        (await administration.CreateAsync(
            context.GetActor(), request.Name, request.Password, request.Role, cancellationToken)).ToResult();

    private static async Task<IResult> SetRoleAsync(
        Guid id,
        RoleRequest request,
        HttpContext context,
        UserAdministration administration,
        CancellationToken cancellationToken) =>
        (await administration.SetRoleAsync(context.GetActor(), id, request.Role, cancellationToken)).ToResult();

    private static async Task<IResult> SetEnabledAsync(
        Guid id,
        EnabledRequest request,
        HttpContext context,
        UserAdministration administration,
        CancellationToken cancellationToken) =>
        (await administration.SetEnabledAsync(
            context.GetActor(), id, request.IsEnabled, cancellationToken)).ToResult();

    private static async Task<IResult> ResetMfaAsync(
        Guid id,
        HttpContext context,
        UserAdministration administration,
        IUserAccounts accounts,
        CancellationToken cancellationToken) =>
        (await administration.ResetMfaAsync(
            context.GetActor(), await accounts.FindAsync(id), cancellationToken)).ToResult();

    private sealed record UserView(Guid Id, string Name, UserRole Role, bool IsEnabled, bool IsMfaEnabled);

    private sealed record CreateUserRequest(string Name, string Password, UserRole Role);

    private sealed record RoleRequest(UserRole Role);

    private sealed record EnabledRequest(bool IsEnabled);
}
