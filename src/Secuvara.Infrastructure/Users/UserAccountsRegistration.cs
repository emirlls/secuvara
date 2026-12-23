using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Application.Users;
using Secuvara.Infrastructure.Storage;

namespace Secuvara.Infrastructure.Users;

internal static class UserAccountsRegistration
{
    public static void AddUserAccounts(this IServiceCollection services)
    {
        services.AddScoped(provider =>
            provider.GetRequiredService<IDbContextFactory<SecuvaraDbContext>>().CreateDbContext());
        services.AddScoped<IUserAccounts, UserAccounts>();
        services
            .AddIdentityCore<PanelUser>(options =>
            {
                // Length protects better than rules about which characters to use.
                options.Password.RequiredLength = 12;
                options.Password.RequiredUniqueChars = 5;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<SecuvaraDbContext>()
            .AddTokenProvider<AuthenticatorTokenProvider<PanelUser>>(TokenOptions.DefaultAuthenticatorProvider);
    }
}
