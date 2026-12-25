using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Demo;

/// <summary>Prepares the demo before the panel opens, and then keeps something happening.</summary>
internal sealed partial class DemoWorker(DemoData data, TimeProvider timeProvider, ILogger<DemoWorker> logger)
    : BackgroundService
{
    private const int HeartbeatsPerAttack = 3;

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await data.CreateHistoryAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SensorHealth.HeartbeatInterval, timeProvider);

        for (var beat = 1; await timer.WaitForNextTickAsync(stoppingToken); beat++)
        {
            try
            {
                await data.ReportHeartbeatsAsync(stoppingToken);

                if (beat % HeartbeatsPerAttack == 0)
                {
                    await data.AttackAsync(stoppingToken);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The demo could not invent an attack. Trying again.")]
    private partial void LogFailed(Exception exception);
}
