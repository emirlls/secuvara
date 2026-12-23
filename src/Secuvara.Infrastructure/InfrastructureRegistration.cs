using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Application.Audit;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Network;
using Secuvara.Application.Settings;
using Secuvara.Infrastructure.Mail;
using Secuvara.Infrastructure.Rules;
using Secuvara.Infrastructure.Storage;
using Secuvara.Infrastructure.Users;

namespace Secuvara.Infrastructure;

public static class InfrastructureRegistration
{
    private const string DatabaseFile = "secuvara.db";

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string dataDirectory)
    {
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(dataDirectory, DatabaseFile),
            ForeignKeys = true,
        };

        services.AddPooledDbContextFactory<SecuvaraDbContext>(
            options => options.UseSqlite(connection.ConnectionString));
        services.AddSingleton<DetectionStore>();
        services.AddSingleton<IDetectionStore>(provider => provider.GetRequiredService<DetectionStore>());
        services.AddSingleton<IRetentionStore>(provider => provider.GetRequiredService<DetectionStore>());
        services.AddSingleton<IIncidentReader, IncidentReader>();
        services.AddSingleton<IIncidentActivityStore, IncidentActivityStore>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<INetworkStore, NetworkStore>();
        services.AddSingleton<IAuditLog, AuditLog>();
        services.AddSingleton<IRecipientStore, RecipientStore>();
        services.AddSingleton<IMailQueue, MailQueue>();
        services.AddSingleton<IMailPasswordStore, MailPasswordStore>();
        services.AddSingleton<IMailTransport, SmtpTransport>();
        services.AddUserAccounts();
        services.AddSingleton(_ => BuiltInRules.LoadCatalog());

        return services;
    }

    public static async Task MigrateDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        var factory = services.GetRequiredService<IDbContextFactory<SecuvaraDbContext>>();
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await context.Database.MigrateAsync(cancellationToken);
    }
}
