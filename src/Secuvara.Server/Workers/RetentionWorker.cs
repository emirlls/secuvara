using Secuvara.Application.Detection;

namespace Secuvara.Server.Workers;

/// <summary>Deletes events that turned out to be harmless.</summary>
internal sealed partial class RetentionWorker(
    IEventRetention retention, TimeProvider timeProvider, ILogger<RetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan s_eventLifetime = TimeSpan.FromDays(3);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await retention.DeleteUnusedEventsAsync(timeProvider.GetUtcNow() - s_eventLifetime, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Old events could not be deleted. Trying again in an hour.")]
    private partial void LogFailed(Exception exception);
}
