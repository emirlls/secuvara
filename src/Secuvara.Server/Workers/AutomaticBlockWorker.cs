using Secuvara.Application.Blocking;

namespace Secuvara.Server.Workers;

/// <summary>Decides about the source of every new alert.</summary>
internal sealed partial class AutomaticBlockWorker(
    AlertQueue queue, AutomaticBlocks blocks, TimeProvider timeProvider, ILogger<AutomaticBlockWorker> logger)
    : BackgroundService
{
    private const int Attempts = 3;

    private static readonly TimeSpan s_pause = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var alert in queue.ReadAllAsync(stoppingToken))
        {
            for (var attempt = 1; attempt <= Attempts && !await TryHandleAsync(alert, stoppingToken); attempt++)
            {
                await Task.Delay(s_pause, timeProvider, stoppingToken);
            }
        }
    }

    private async Task<bool> TryHandleAsync(SourceAlert alert, CancellationToken stoppingToken)
    {
        try
        {
            var result = await blocks.HandleAsync(alert, stoppingToken);

            if (result != AutomaticBlockResult.NotMeant)
            {
                LogResult(alert.SourceIp, alert.RuleId, alert.IncidentId, result);
            }

            return true;
        }
        catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
        {
            LogFailed(exception, alert.SourceIp);
            return false;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Automatic block of {Address} because of {Rule} in incident {Incident}: {Result}")]
    private partial void LogResult(string address, string rule, long incident, AutomaticBlockResult result);

    [LoggerMessage(Level = LogLevel.Error, Message = "The source {Address} of an attack could not be blocked.")]
    private partial void LogFailed(Exception exception, string address);
}
