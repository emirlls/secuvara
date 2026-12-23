using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;

namespace Secuvara.Application.Users;

/// <summary>What people may change about their own account.</summary>
public sealed class OwnAccount(IUserAccounts accounts, IAuditLog audit, TimeProvider timeProvider)
{
    /// <summary>
    /// Requires the password even though the person is signed in, so that somebody at an
    /// unattended screen cannot replace the second factor.
    /// </summary>
    /// <returns>The new secret, or null when the password is wrong.</returns>
    public async Task<string?> StartMfaSetupAsync(UserAccount account, string password) =>
        await accounts.CheckPasswordAsync(account, password) ? await accounts.StartMfaSetupAsync(account) : null;

    public async Task<bool> ConfirmMfaSetupAsync(UserAccount account, string code, CancellationToken cancellationToken)
    {
        if (!await accounts.ConfirmMfaSetupAsync(account, code))
        {
            return false;
        }

        await WriteAsync(account, AuditActions.UserMfaEnabled, cancellationToken);
        return true;
    }

    public async Task<UserError> ChangePasswordAsync(
        UserAccount account, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var error = await accounts.ChangePasswordAsync(account, currentPassword, newPassword);

        if (error == UserError.None)
        {
            await WriteAsync(account, AuditActions.UserPasswordChanged, cancellationToken);
        }

        return error;
    }

    /// <summary>Returns false when a value is not supported.</summary>
    public async Task<bool> SetPreferencesAsync(UserAccount account, string? language, string? theme)
    {
        if ((language is not null && !SettingDefinition.Languages.Contains(language))
            || (theme is not null && !SettingDefinition.Themes.Contains(theme)))
        {
            return false;
        }

        await accounts.SetPreferencesAsync(account, language, theme);
        return true;
    }

    private Task WriteAsync(UserAccount account, string action, CancellationToken cancellationToken) =>
        audit.WriteAsync(
            AuditEntry.Create(timeProvider.GetUtcNow(), new Actor(account.Name), action, account.Name),
            cancellationToken);
}
