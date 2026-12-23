using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Network;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor;

public static class SensorRegistration
{
    /// <summary>Adds everything the sensor does the same way on every operating system. The host adds its log sources.</summary>
    public static IServiceCollection AddSensor(this IServiceCollection services, IpcEndpoint endpoint)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => IpcChannel.Create(endpoint));
        services.AddSingleton(provider =>
            new SensorGateway.SensorGatewayClient(provider.GetRequiredService<Grpc.Net.Client.GrpcChannel>()));
        services.AddSingleton<SourceStatusBoard>();
        services.AddHostedService<HeartbeatWorker>();
        services.AddHostedService<LogForwarder>();

        return services;
    }

    /// <summary>Watches the hardware addresses in the network.</summary>
    public static IServiceCollection AddNetwork<TTable>(this IServiceCollection services)
        where TTable : class, INeighborTable =>
        services.AddSingleton<INeighborTable, TTable>().AddHostedService<NetworkWorker>();

    /// <summary>Adds the access logs of a web server that uses the combined format.</summary>
    public static IServiceCollection AddCombinedLogs(
        this IServiceCollection services, string name, IReadOnlyList<string> paths) =>
        services.AddWebLogs(name, paths, () => new CombinedLogParser());

    public static IServiceCollection AddIisLogs(
        this IServiceCollection services, string name, IReadOnlyList<string> paths) =>
        services.AddWebLogs(name, paths, () => new IisLogParser());

    private static IServiceCollection AddWebLogs(
        this IServiceCollection services, string name, IReadOnlyList<string> paths, Func<IWebLogParser> createParser) =>
        services.AddSingleton<ILogSource>(provider => new WebLogSource(
            name,
            paths,
            createParser,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<WebLogSource>>()));
}
