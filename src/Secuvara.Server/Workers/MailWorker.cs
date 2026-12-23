using Secuvara.Application.Mail;

namespace Secuvara.Server.Workers;

/// <summary>Creates and sends mail. Runs apart from detection, which must not wait for a mail server.</summary>
internal sealed partial class MailWorker(
    Notifications notifications, MailDelivery delivery, TimeProvider timeProvider, ILogger<MailWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await notifications.QueueAsync(stoppingToken);
                await delivery.SendDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Mail could not be processed. Trying again.")]
    private partial void LogFailed(Exception exception);
}
