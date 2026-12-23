using Secuvara.Infrastructure;

namespace Secuvara.Server.Storage;

/// <summary>Brings the database up to date. Registered first, so nothing uses it before that.</summary>
internal sealed class DatabaseMigration(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => services.MigrateDatabaseAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
