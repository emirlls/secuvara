using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Access;
using Secuvara.Application.Users;

namespace Secuvara.Infrastructure.Users;

/// <summary>Accounts on top of ASP.NET Core Identity, which handles passwords and codes.</summary>
internal sealed class UserAccounts(UserManager<PanelUser> users, TimeProvider timeProvider) : IUserAccounts
{
    private const int MfaCodeLength = 6;

    // Identity accepts the codes of five steps, to allow for clocks that differ.
    private const int RememberedMfaCodes = 5;

    private static readonly string s_unknownUserHash =
        new PasswordHasher<PanelUser>().HashPassword(new PanelUser(), Guid.NewGuid().ToString());

    public async Task<IReadOnlyList<UserAccount>> ListAsync(CancellationToken cancellationToken) =>
        [.. (await users.Users.AsNoTracking().OrderBy(u => u.UserName).ToListAsync(cancellationToken)).Select(ToAccount)];

    public Task<bool> AnyAsync(CancellationToken cancellationToken) => users.Users.AnyAsync(cancellationToken);

    public async Task<UserAccount?> FindAsync(Guid id) =>
        await users.FindByIdAsync(id.ToString()) is { } user ? ToAccount(user) : null;

    public async Task<UserAccount?> FindByNameAsync(string name) =>
        await users.FindByNameAsync(name) is { } user ? ToAccount(user) : null;

    public async Task<UserError> CreateAsync(string name, string password, UserRole role) =>
        ToError(await users.CreateAsync(new PanelUser { UserName = name, Role = role }, password));

    public async Task<bool> CheckPasswordAsync(UserAccount? account, string password)
    {
        if (account is null)
        {
            users.PasswordHasher.VerifyHashedPassword(new PanelUser(), s_unknownUserHash, password);
            return false;
        }

        var user = await LoadAsync(account);
        var isCorrect = await users.CheckPasswordAsync(user, password);

        // With a second factor, a correct password alone does not end a series of failures.
        return await CountAsync(user, isCorrect, isComplete: !user.TwoFactorEnabled);
    }

    public async Task<bool> CheckMfaCodeAsync(UserAccount account, string code)
    {
        var user = await LoadAsync(account);
        code = Normalize(code);

        if (!await CountAsync(user, await VerifyCodeAsync(user, code), isComplete: true))
        {
            return false;
        }

        Remember(user, code);
        Ensure(await users.UpdateAsync(user));
        return true;
    }

    public async Task<string> StartMfaSetupAsync(UserAccount account)
    {
        var user = await LoadAsync(account);
        Ensure(await users.SetTwoFactorEnabledAsync(user, false));
        Ensure(await users.ResetAuthenticatorKeyAsync(user));
        return (await users.GetAuthenticatorKeyAsync(user))!;
    }

    public async Task<bool> ConfirmMfaSetupAsync(UserAccount account, string code)
    {
        var user = await LoadAsync(account);
        code = Normalize(code);

        if (await users.GetAuthenticatorKeyAsync(user) is null || !await VerifyCodeAsync(user, code))
        {
            return false;
        }

        Remember(user, code);
        Ensure(await users.SetTwoFactorEnabledAsync(user, true));
        return true;
    }

    public async Task ResetMfaAsync(UserAccount account)
    {
        var user = await LoadAsync(account);
        Ensure(await users.SetTwoFactorEnabledAsync(user, false));
        Ensure(await users.ResetAuthenticatorKeyAsync(user));
    }

    public async Task<UserError> ChangePasswordAsync(UserAccount account, string currentPassword, string newPassword)
    {
        if (!await CheckPasswordAsync(account, currentPassword))
        {
            return UserError.WrongPassword;
        }

        return ToError(await users.ChangePasswordAsync(await LoadAsync(account), currentPassword, newPassword));
    }

    public async Task SetRoleAsync(UserAccount account, UserRole role)
    {
        var user = await LoadAsync(account);
        user.Role = role;
        Ensure(await users.UpdateSecurityStampAsync(user));
    }

    public async Task SetEnabledAsync(UserAccount account, bool enabled)
    {
        var user = await LoadAsync(account);
        user.IsEnabled = enabled;
        Ensure(await users.UpdateSecurityStampAsync(user));
    }

    public async Task SetPreferencesAsync(UserAccount account, string? language, string? theme)
    {
        var user = await LoadAsync(account);
        user.Language = language;
        user.Theme = theme;
        Ensure(await users.UpdateAsync(user));
    }

    private static UserAccount ToAccount(PanelUser user) => new(
        user.Id,
        user.UserName!,
        user.Role,
        user.IsEnabled,
        user.TwoFactorEnabled,
        user.Language,
        user.Theme,
        user.SecurityStamp!);

    private static UserError ToError(IdentityResult result) => result.Errors.FirstOrDefault()?.Code switch
    {
        null => UserError.None,
        nameof(IdentityErrorDescriber.DuplicateUserName) => UserError.NameTaken,
        nameof(IdentityErrorDescriber.InvalidUserName) => UserError.InvalidName,
        nameof(IdentityErrorDescriber.PasswordTooShort) => UserError.WeakPassword,
        nameof(IdentityErrorDescriber.PasswordRequiresUniqueChars) => UserError.WeakPassword,
        var code => throw new InvalidOperationException($"The account could not be saved: {code}"),
    };

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException($"The account could not be saved: {result}");
        }
    }

    private static string Normalize(string code) => code.Replace(" ", string.Empty, StringComparison.Ordinal);

    private static void Remember(PanelUser user, string code) => user.UsedMfaCodes = string.Join(
        ' ', user.UsedMfaCodes.Split(' ', StringSplitOptions.RemoveEmptyEntries).Append(code).TakeLast(RememberedMfaCodes));

    /// <summary>Counts a failure, and refuses even correct input while the account is locked.</summary>
    private async Task<bool> CountAsync(PanelUser user, bool isCorrect, bool isComplete)
    {
        var now = timeProvider.GetUtcNow();

        if (user.LockoutEnd > now)
        {
            return false;
        }

        // Identity can only lock for the same time again and again.
        if (!isCorrect)
        {
            var isForgotten = user.LockoutEnd < now - SignInDelay.ForgottenAfter;
            user.AccessFailedCount = isForgotten ? 1 : user.AccessFailedCount + 1;
            user.LockoutEnd = SignInDelay.After(user.AccessFailedCount) is var delay && delay > TimeSpan.Zero
                ? now + delay
                : null;
            Ensure(await users.UpdateAsync(user));
        }
        else if (isComplete && user.AccessFailedCount > 0)
        {
            user.AccessFailedCount = 0;
            user.LockoutEnd = null;
            Ensure(await users.UpdateAsync(user));
        }

        return isCorrect;
    }

    // Identity reads codes as numbers. Without the check of the format, "0123456" would be a second
    // way to write "123456" and would work again.
    private async Task<bool> VerifyCodeAsync(PanelUser user, string code) =>
        code.Length == MfaCodeLength
        && code.All(char.IsAsciiDigit)
        && !user.UsedMfaCodes.Split(' ').Contains(code)
        && await users.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code);

    private async Task<PanelUser> LoadAsync(UserAccount account) =>
        await users.FindByIdAsync(account.Id.ToString())
        ?? throw new InvalidOperationException("The account no longer exists.");
}
