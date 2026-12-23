using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Sensor;

public static class SensorRegistration
{
    /// <summary>Adds everything the sensor does the same way on every operating system.</summary>
    public static IServiceCollection AddSensor(this IServiceCollection services, IpcEndpoint endpoint)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => IpcChannel.Create(endpoint));
        services.AddSingleton(provider =>
            new SensorGateway.SensorGatewayClient(provider.GetRequiredService<Grpc.Net.Client.GrpcChannel>()));
        services.AddHostedService<HeartbeatWorker>();

        return services;
    }
}
