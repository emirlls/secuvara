using Microsoft.AspNetCore.Identity;
using Secuvara.Application.Access;

namespace Secuvara.Infrastructure.Users;

internal sealed class PanelUser : IdentityUser<Guid>
{
    public UserRole Role { get; set; }

    public bool IsEnabled { get; set; } = true;

    public string? Language { get; set; }

    public string? Theme { get; set; }

    /// <summary>
    /// The codes of the second factor that were accepted last, separated by spaces. They must not be
    /// accepted again.
    /// </summary>
    public string UsedMfaCodes { get; set; } = string.Empty;
}
