using Secuvara.Application.Detection;

namespace Secuvara.Server.Workers;

/// <summary>Deletes old data once an hour.</summary>
internal sealed partial class RetentionWorker(
    Retention retention, TimeProvider timeProvider, ILogger<RetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await retention.ApplyAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Old data could not be deleted. Trying again in an hour.")]
    private partial void LogFailed(Exception exception);
}
