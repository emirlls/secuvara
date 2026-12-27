using Secuvara.Application.Updates;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Workers;

/// <summary>Looks for a newer version. Unless an administrator turned that on, it connects to nobody.</summary>
internal sealed partial class UpdateWorker(
    UpdateCheck updates, TimeProvider timeProvider, ILogger<UpdateWorker> logger) : BackgroundService
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var before = (updates.Newer, updates.HasFailed);

            try
            {
                await updates.RunDueAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }

            if (updates.Newer is { } newer && newer != before.Newer)
            {
                LogNewer(newer, UpdateCheck.Page);
            }

            if (updates.HasFailed && !before.HasFailed)
            {
                LogNoAnswer();
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {Version} is available: {Page}")]
    private partial void LogNewer(SoftwareVersion version, Uri page);

    [LoggerMessage(Level = LogLevel.Warning, Message = "GitHub does not say which version is the newest. Trying again every hour.")]
    private partial void LogNoAnswer();

    [LoggerMessage(Level = LogLevel.Error, Message = "Looking for a newer version failed. Trying again.")]
    private partial void LogFailed(Exception exception);
}
