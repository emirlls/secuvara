using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Secuvara.Contracts.Startup;

/// <summary>Lets the operating system start a program again after a crash.</summary>
public static class CrashedHost
{
    private const int Failure = 1;

    /// <summary>
    /// Ends the program with an error when one of its background services failed. The host would stop
    /// as if somebody had asked for it, and neither systemd nor Windows starts such a program again.
    /// </summary>
    /// <param name="host">The program, before it starts.</param>
    /// <param name="exit">Ends the process. Only tests need another way.</param>
    public static void FailAfterCrash(this IHost host, Action<int>? exit = null)
    {
        // By now everything had the chance to clean up, but Windows was not told of a normal stop yet.
        host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.Register(() =>
        {
            if (host.Services.GetServices<IHostedService>().OfType<BackgroundService>()
                .Any(service => service.ExecuteTask is { IsFaulted: true }))
            {
                (exit ?? Environment.Exit)(Failure);
            }
        });
    }
}
