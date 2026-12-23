using Secuvara.Application.Access;
using Secuvara.Application.Audit;

namespace Secuvara.Application.Users;

public sealed class SignIn(IUserAccounts accounts, IAuditLog audit, TimeProvider timeProvider)
{
    /// <param name="name">The account name.</param>
    /// <param name="password">The password.</param>
    /// <param name="code">The code of the second factor, when the caller already asked for it.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<SignInResult> ExecuteAsync(
        string name, string password, string? code, CancellationToken cancellationToken)
    {
        var account = await accounts.FindByNameAsync(name);

        if (!await accounts.CheckPasswordAsync(account, password) || account is not { IsEnabled: true })
        {
            return await RefuseAsync(account, SignInStatus.Refused, cancellationToken);
        }

        if (account.IsMfaEnabled)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return new SignInResult(SignInStatus.CodeRequired);
            }

            if (!await accounts.CheckMfaCodeAsync(account, code))
            {
                return await RefuseAsync(account, SignInStatus.WrongCode, cancellationToken);
            }
        }

        await audit.WriteAsync(
            AuditEntry.Create(timeProvider.GetUtcNow(), new Actor(account.Name), AuditActions.SignedIn),
            cancellationToken);

        return new SignInResult(SignInStatus.SignedIn, account);
    }

    // People sometimes type their password into the wrong field, so unknown names are not logged.
    private async Task<SignInResult> RefuseAsync(
        UserAccount? account, SignInStatus status, CancellationToken cancellationToken)
    {
        await audit.WriteAsync(
            AuditEntry.Create(timeProvider.GetUtcNow(), Actor.Anonymous, AuditActions.SignInFailed, account?.Name),
            cancellationToken);

        return new SignInResult(status);
    }
}

public enum SignInStatus
{
    SignedIn,
    CodeRequired,
    WrongCode,

    /// <summary>The name, the password or the account itself is not accepted. Callers cannot tell which.</summary>
    Refused,
}

public sealed record SignInResult(SignInStatus Status, UserAccount? Account = null);
