using Grpc.Net.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;
using Secuvara.Sensor.Blocking;
using Secuvara.Sensor.Network;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor;

public static class SensorRegistration
{
    /// <summary>Adds everything the sensor does the same way on every operating system. The host adds its log sources.</summary>
    /// <param name="services">Where to add it.</param>
    /// <param name="createChannel">Connects to the server, see <see cref="ServerChannel"/>.</param>
    public static IServiceCollection AddSensor(this IServiceCollection services, Func<GrpcChannel> createChannel)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => createChannel());
        services.AddSingleton(provider =>
            new SensorGateway.SensorGatewayClient(provider.GetRequiredService<GrpcChannel>()));
        services.AddSingleton<SourceStatusBoard>();
        services.TryAddSingleton(new ServerHost(Name: null));
        services.AddSingleton<AddressBlocking>();
        services.AddHostedService<HeartbeatWorker>();
        services.AddHostedService<LogForwarder>();

        return services;
    }

    /// <summary>Blocks addresses in this firewall, if an administrator of this machine allowed it.</summary>
    public static IServiceCollection AddBlocking<TFirewall>(this IServiceCollection services)
        where TFirewall : class, IAddressFirewall => !BlockingConsent.IsGiven(BlockingConsent.FindPath())
            ? services
            : services
                .AddSingleton<IAddressFirewall, TFirewall>()
                .Replace(ServiceDescriptor.Singleton(
                    new ServerHost(ServerConnection.Load(ServerConnection.FindPath())?.Server.Host)));

    /// <summary>Watches the hardware addresses in the network.</summary>
    public static IServiceCollection AddNetwork<TTable>(this IServiceCollection services)
        where TTable : class, INeighborTable =>
        services.AddSingleton<INeighborTable, TTable>().AddHostedService<NetworkWorker>();

    /// <summary>Adds the access logs of a web server that uses the combined format.</summary>
    public static IServiceCollection AddCombinedLogs(
        this IServiceCollection services, string name, IReadOnlyList<string> paths) =>
        services.AddLogFiles(name, paths, _ => new CombinedLogParser());

    public static IServiceCollection AddIisLogs(
        this IServiceCollection services, string name, IReadOnlyList<string> paths) =>
        services.AddLogFiles(name, paths, _ => new IisLogParser());

    /// <summary>Adds the log about logins and accounts of a Linux without a journal.</summary>
    public static IServiceCollection AddAuthLog(
        this IServiceCollection services, IReadOnlyList<string> paths, Func<SourceState> findState) =>
        services.AddLogFiles("syslog/auth", paths, time => new AuthLogParser(time), findState);

    /// <summary>Adds the log of the audit system of Linux.</summary>
    /// <param name="services">Where to add it.</param>
    /// <param name="findUser">Finds the name for the number of an account.</param>
    /// <param name="findState">Returns whether the audit system writes what is needed.</param>
    public static IServiceCollection AddAuditLog(
        this IServiceCollection services, Func<string, string?> findUser, Func<SourceState> findState) =>
        services.AddLogFiles(
            "processes/webserver", ["/var/log/audit/audit.log"], _ => new AuditLogParser(findUser), findState);

    public static IServiceCollection AddWindowsFirewallLog(
        this IServiceCollection services, IReadOnlyList<string> paths, Func<SourceState> findState) =>
        services.AddLogFiles(
            "firewall/windows", paths, time => new WindowsFirewallLogParser(new BlockedConnections(time)), findState);

    /// <summary>Watches folders for new files.</summary>
    internal static IServiceCollection AddFiles<TFacts>(
        this IServiceCollection services, string name, params FileWatch[] watches)
        where TFacts : IFileFacts, new() =>
        services.AddSingleton<ILogSource>(provider =>
            new NewFileSource(name, watches, new TFacts(), provider.GetRequiredService<TimeProvider>()));

    internal static IServiceCollection AddLines<TFacts>(
        this IServiceCollection services, string name, params LineWatch[] watches)
        where TFacts : IFileFacts, new() =>
        services.AddSingleton<ILogSource>(provider =>
            new NewLineSource(name, watches, new TFacts(), provider.GetRequiredService<TimeProvider>()));

    /// <summary>Watches autorun locations, such as registry Run keys, for new entries.</summary>
    internal static IServiceCollection AddAutorun(
        this IServiceCollection services, string name, Func<IReadOnlyList<AutorunEntry>> read) =>
        services.AddSingleton<ILogSource>(provider =>
            new RegistryAutorunSource(name, read, provider.GetRequiredService<TimeProvider>()));

    /// <summary>Watches whether the antivirus protection stays on.</summary>
    internal static IServiceCollection AddProtection(
        this IServiceCollection services, string name, Func<ProtectionState> findState) =>
        services.AddSingleton<ILogSource>(provider =>
            new ProtectionSource(name, findState, provider.GetRequiredService<TimeProvider>()));

    /// <summary>Adds a log that administrators can turn off.</summary>
    internal static IServiceCollection AddSwitched(
        this IServiceCollection services, Func<IServiceProvider, ILogSource> create, Func<SourceState> findState) =>
        services.AddSingleton<ILogSource>(provider =>
            new SwitchedLogSource(create(provider), findState, provider.GetRequiredService<TimeProvider>()));

    private static IServiceCollection AddLogFiles(
        this IServiceCollection services,
        string name,
        IReadOnlyList<string> paths,
        Func<TimeProvider, ILogLineParser> createParser,
        Func<SourceState>? findState = null)
    {
        return findState is null ? services.AddSingleton(Create) : services.AddSwitched(Create, findState);

        ILogSource Create(IServiceProvider provider)
        {
            var timeProvider = provider.GetRequiredService<TimeProvider>();

            return new LogFileSource(
                name,
                paths,
                () => createParser(timeProvider),
                timeProvider,
                provider.GetRequiredService<ILogger<LogFileSource>>());
        }
    }
}
