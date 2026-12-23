using Secuvara.Application.Access;

namespace Secuvara.Application.Users;

/// <param name="Language">Null means that the default of the system applies.</param>
/// <param name="Theme">Null means that the default of the system applies.</param>
/// <param name="SessionStamp">Changes when open sessions must end.</param>
public sealed record UserAccount(
    Guid Id,
    string Name,
    UserRole Role,
    bool IsEnabled,
    bool IsMfaEnabled,
    string? Language,
    string? Theme,
    string SessionStamp)
{
    /// <summary>Administrators can do nothing else before they have set up a second factor.</summary>
    public bool MustSetUpMfa => Role == UserRole.Administrator && !IsMfaEnabled;
}
