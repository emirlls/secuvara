using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Application.Audit;
using Secuvara.Application.Backups;
using Secuvara.Application.Blocking;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Network;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Application.Threats;
using Secuvara.Application.Updates;
using Secuvara.Application.Webhooks;
using Secuvara.Infrastructure.Mail;
using Secuvara.Infrastructure.Rules;
using Secuvara.Infrastructure.Storage;
using Secuvara.Infrastructure.Threats;
using Secuvara.Infrastructure.Updates;
using Secuvara.Infrastructure.Users;
using Secuvara.Infrastructure.Webhooks;

namespace Secuvara.Infrastructure;

public static class InfrastructureRegistration
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string dataDirectory)
    {
        var files = new DatabaseFiles(dataDirectory);
        var connection = new SqliteConnectionStringBuilder
        {
            DataSource = files.Database,
            ForeignKeys = true,
        };

        services.AddPooledDbContextFactory<SecuvaraDbContext>(
            options => options.UseSqlite(connection.ConnectionString));
        services.AddSingleton(files);
        services.AddSingleton<DatabasePreparation>();
        services.AddSingleton<IBackupStore, BackupStore>();
        services.AddSingleton<DetectionStore>();
        services.AddSingleton<IDetectionStore>(provider => provider.GetRequiredService<DetectionStore>());
        services.AddSingleton<IRetentionStore>(provider => provider.GetRequiredService<DetectionStore>());
        services.AddSingleton<IIncidentReader, IncidentReader>();
        services.AddSingleton<IIncidentActivityStore, IncidentActivityStore>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<INetworkStore, NetworkStore>();
        services.AddSingleton<IAuditLog, AuditLog>();
        services.AddSingleton<IRecipientStore, RecipientStore>();
        services.AddSingleton<IPentestStore, PentestStore>();
        services.AddSingleton<ISelfTestStore, SelfTestStore>();
        services.AddSingleton<ISensorStore, SensorStore>();
        services.AddSingleton<IMailQueue, MailQueue>();
        services.AddSingleton<IMailPasswordStore, MailPasswordStore>();
        services.AddSingleton<IMailTransport, SmtpTransport>();
        services.AddSingleton<IWebhookStore, WebhookStore>();
        services.AddSingleton<IWebhookTransport, HttpWebhookTransport>();
        services.AddSingleton<IAddressBlockStore, AddressBlockStore>();
        services.AddSingleton<IThreatListStore, ThreatListStore>();
        services.AddSingleton<IThreatListSource, HttpThreatListSource>();
        services.AddSingleton<IReleaseSource>(_ => new GitHubReleaseSource(GitHubReleaseSource.DefaultAddress));
        services.AddUserAccounts();
        services.AddSingleton<IRuleValidator, RuleValidator>();
        services.AddSingleton(_ => BuiltInRules.LoadCatalog());

        return services;
    }

    /// <summary>Must finish before anything uses the database.</summary>
    public static Task PrepareDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<DatabasePreparation>().RunAsync(cancellationToken);
}
