using Secuvara.Contracts;
using Secuvara.Contracts.Remote;
using Secuvara.Contracts.Startup;

namespace Secuvara.Server;

/// <summary>
/// A machine that is watched by a server elsewhere. Its own server stays installed and running but
/// does nothing, so that neither an upgrade nor a restart brings it back by accident.
/// </summary>
internal static partial class JoinedMachine
{
    /// <summary>Whether an administrator let this machine join.</summary>
    /// <remarks>The server may not look into the file. Whoever owns the directory decides what is in it.</remarks>
    public static bool IsThis(string connectionPath) =>
        File.Exists(connectionPath) && StartupFileLocation.IsTrusted(Path.GetDirectoryName(connectionPath)!);

    public static IHost CreateIdleHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.Services.AddWindowsService(options => options.ServiceName = ServiceNames.WindowsServer);
        builder.Services.AddSystemd();
        builder.Services.AddHostedService<Idle>();
        return builder.Build();
    }

    private sealed partial class Idle(ILogger<Idle> logger) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            LogIdle();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        [LoggerMessage(
            Level = LogLevel.Information,
            Message = "This machine reports to another server. The server on this machine does nothing until 'secuvara leave'.")]
        private partial void LogIdle();
    }
}
