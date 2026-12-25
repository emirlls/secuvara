using Secuvara.Application.Threats;

namespace Secuvara.Server.Workers;

/// <summary>Keeps the threat lists up to date. Without any list, it connects to nobody.</summary>
internal sealed partial class ThreatListWorker(
    ThreatListUpdates updates, TimeProvider timeProvider, ILogger<ThreatListWorker> logger) : BackgroundService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await updates.UpdateDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The threat lists could not be updated. Trying again.")]
    private partial void LogFailed(Exception exception);
}
