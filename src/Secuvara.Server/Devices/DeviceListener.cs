using Secuvara.Contracts.Startup;
using Secuvara.Server.Workers;

namespace Secuvara.Server.Devices;

/// <summary>Lets routers and firewalls send messages, if the startup file says so.</summary>
internal static class DeviceListener
{
    /// <exception cref="InvalidStartupFileException">The section contains a mistake.</exception>
    public static void AddDeviceListener(this IServiceCollection services, DeviceListenerOptions options)
    {
        var listening = options.Read();
        services.AddSingleton(new DeviceDirectory(listening));

        if (listening is not null)
        {
            services.AddSingleton(listening);
            services.AddSingleton<DeviceWorker>();
            services.AddHostedService(provider => provider.GetRequiredService<DeviceWorker>());
        }
    }
}
