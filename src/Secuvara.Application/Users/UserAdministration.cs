using Secuvara.Application.Access;
using Secuvara.Application.Audit;

namespace Secuvara.Application.Users;

public sealed class UserAdministration(
    IUserAccounts accounts, SetupCodes setupCodes, IAuditLog audit, TimeProvider timeProvider)
{
    // Two administrators who demote each other at the same time must not both succeed.
    private static readonly SemaphoreSlim s_lock = new(initialCount: 1);

    public Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken) =>
        accounts.ListAsync(cancellationToken);

    public async Task<string> CreateSetupCodeAsync(Actor actor, CancellationToken cancellationToken)
    {
        await WriteAsync(actor, AuditActions.SetupCodeCreated, null, null, null, cancellationToken);
        return setupCodes.Create();
    }

    /// <summary>
    /// Creates an administrator for somebody with a setup code. This also works when there are
    /// accounts already, which is the way back in after a lost password.
    /// </summary>
    /// <returns>The error, or null when the setup code is not valid.</returns>
    public async Task<UserError?> SetUpAsync(
        string setupCode, string name, string password, CancellationToken cancellationToken)
    {
        await s_lock.WaitAsync(cancellationToken);

        try
        {
            if (!setupCodes.IsValid(setupCode))
            {
                return null;
            }

            var error = await CreateAsync(new Actor("setup-code"), name, password, UserRole.Administrator, cancellationToken);

            if (error == UserError.None)
            {
                setupCodes.Invalidate();
            }

            return error;
        }
        finally
        {
            s_lock.Release();
        }
    }

    public async Task<UserError> CreateAsync(
        Actor actor, string name, string password, UserRole role, CancellationToken cancellationToken)
    {
        var error = await accounts.CreateAsync(name, password, role);

        if (error == UserError.None)
        {
            await WriteAsync(actor, AuditActions.UserCreated, name, null, $"{role}", cancellationToken);
        }

        return error;
    }

    public Task<UserError> SetRoleAsync(Actor actor, Guid id, UserRole role, CancellationToken cancellationToken) =>
        ChangeAsync(id, account => account.Role != role, role != UserRole.Administrator, async account =>
        {
            await accounts.SetRoleAsync(account, role);
            await WriteAsync(
                actor, AuditActions.UserRoleChanged, account.Name, $"{account.Role}", $"{role}", cancellationToken);
        }, cancellationToken);

    public Task<UserError> SetEnabledAsync(Actor actor, Guid id, bool enabled, CancellationToken cancellationToken) =>
        ChangeAsync(id, account => account.IsEnabled != enabled, !enabled, async account =>
        {
            await accounts.SetEnabledAsync(account, enabled);
            await WriteAsync(
                actor,
                AuditActions.UserEnabledChanged,
                account.Name,
                enabled ? "off" : "on",
                enabled ? "on" : "off",
                cancellationToken);
        }, cancellationToken);

    public async Task<UserError> ResetMfaAsync(Actor actor, UserAccount? account, CancellationToken cancellationToken)
    {
        if (account is null)
        {
            return UserError.NotFound;
        }

        await accounts.ResetMfaAsync(account);
        await WriteAsync(actor, AuditActions.UserMfaReset, account.Name, null, null, cancellationToken);
        return UserError.None;
    }

    private async Task<UserError> ChangeAsync(
        Guid id,
        Func<UserAccount, bool> isNeeded,
        bool removesAdministrator,
        Func<UserAccount, Task> change,
        CancellationToken cancellationToken)
    {
        await s_lock.WaitAsync(cancellationToken);

        try
        {
            var all = await accounts.ListAsync(cancellationToken);

            if (all.FirstOrDefault(account => account.Id == id) is not { } account)
            {
                return UserError.NotFound;
            }

            if (!isNeeded(account))
            {
                return UserError.None;
            }

            if (removesAdministrator && all.Where(IsActiveAdministrator).All(other => other.Id == id) && IsActiveAdministrator(account))
            {
                return UserError.LastAdministrator;
            }

            await change(account);
            return UserError.None;
        }
        finally
        {
            s_lock.Release();
        }
    }

    private static bool IsActiveAdministrator(UserAccount account) =>
        account is { Role: UserRole.Administrator, IsEnabled: true };

    private Task WriteAsync(
        Actor actor, string action, string? target, string? before, string? after, CancellationToken cancellationToken) =>
        audit.WriteAsync(
            AuditEntry.Create(timeProvider.GetUtcNow(), actor, action, target, before, after), cancellationToken);
}
