using Secuvara.Application.Access;

namespace Secuvara.Application.Users;

/// <summary>Stores accounts and checks passwords and codes.</summary>
public interface IUserAccounts
{
    Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken);

    Task<bool> AnyAsync(CancellationToken cancellationToken);

    Task<UserAccount?> FindAsync(Guid id);

    Task<UserAccount?> FindByNameAsync(string name);

    Task<UserError> CreateAsync(string name, string password, UserRole role);

    /// <summary>
    /// Takes the same time for unknown accounts. Too many failures lock the account for a while,
    /// during which the correct password is refused too.
    /// </summary>
    Task<bool> CheckPasswordAsync(UserAccount? account, string password);

    /// <summary>Accepts every code only once. Failures count like wrong passwords.</summary>
    Task<bool> CheckMfaCodeAsync(UserAccount account, string code);

    /// <summary>Returns a new secret. It is not used until a code made from it was confirmed.</summary>
    Task<string> StartMfaSetupAsync(UserAccount account);

    Task<bool> ConfirmMfaSetupAsync(UserAccount account, string code);

    Task ResetMfaAsync(UserAccount account);

    Task<UserError> ChangePasswordAsync(UserAccount account, string currentPassword, string newPassword);

    Task SetRoleAsync(UserAccount account, UserRole role);

    Task SetEnabledAsync(UserAccount account, bool enabled);

    Task SetPreferencesAsync(UserAccount account, string? language, string? theme);
}

public enum UserError
{
    None,
    NotFound,
    InvalidName,
    NameTaken,
    WeakPassword,
    WrongPassword,

    /// <summary>Without an administrator nobody could manage Secuvara any more.</summary>
    LastAdministrator,
}
