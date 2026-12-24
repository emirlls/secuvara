using Secuvara.Application.Sensors;
using Secuvara.Infrastructure;

namespace Secuvara.Server.Storage;

/// <summary>Restores a waiting backup, brings the database up to date and loads who may connect. Registered first, so nothing uses it before that.</summary>
internal sealed class DatabaseStartup(IServiceProvider services, SensorAdministration sensors) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await services.PrepareDatabaseAsync(cancellationToken);
        await sensors.LoadAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
