using Secuvara.Infrastructure;

namespace Secuvara.Server.Storage;

/// <summary>Restores a waiting backup and brings the database up to date. Registered first, so nothing uses it before that.</summary>
internal sealed class DatabaseStartup(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => services.PrepareDatabaseAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
