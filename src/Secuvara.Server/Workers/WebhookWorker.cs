using Secuvara.Application.Webhooks;

namespace Secuvara.Server.Workers;

/// <summary>Sends messages to webhooks. Runs apart from mail, so that neither waits for the other.</summary>
internal sealed partial class WebhookWorker(
    WebhookDelivery delivery, TimeProvider timeProvider, ILogger<WebhookWorker> logger) : BackgroundService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await delivery.SendDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Webhooks could not be processed. Trying again.")]
    private partial void LogFailed(Exception exception);
}
