using Secuvara.Application.Detection;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Events;

namespace Secuvara.Server.Workers;

/// <summary>Turns a loss of visibility into an event, so that it is handled like any attack.</summary>
internal sealed partial class VisibilityWorker(
    VisibilityCheck check, EventIngestion ingestion, TimeProvider timeProvider, ILogger<VisibilityWorker> logger)
    : BackgroundService
{
    // Has no slash, unlike the sources of the sensor, which therefore cannot use it.
    private const string Source = "secuvara";

    private static readonly TimeSpan s_interval = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(s_interval, timeProvider);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CheckAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogFailed(exception);
            }
        }
    }

    private async Task CheckAsync(CancellationToken cancellationToken)
    {
        var problems = check.FindNewProblems();

        if (problems.Count == 0)
        {
            return;
        }

        await ingestion.IngestAsync(Source, position: null, [.. problems.Select(ToEvent)], cancellationToken);
        check.MarkReported(problems);
    }

    private SecurityEvent ToEvent(string problem)
    {
        var id = Guid.CreateVersion7();
        var now = timeProvider.GetUtcNow();

        return new SecurityEvent
        {
            Id = id,
            Type = EventTypes.VisibilityLost,
            OccurredAtUtc = now,
            ObservedAtUtc = now,
            Source = Source,
            SourceRef = id.ToString(),
            Host = Environment.MachineName,
            Excerpt = problem,
        };
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The loss of visibility could not be saved. Trying again.")]
    private partial void LogFailed(Exception exception);
}
