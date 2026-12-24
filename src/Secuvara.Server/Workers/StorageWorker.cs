using System.Globalization;
using Secuvara.Application.Detection;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Events;

namespace Secuvara.Server.Workers;

/// <summary>Watches the size of the database, and turns too little space into an event like any other.</summary>
internal sealed partial class StorageWorker(
    StorageLimit limit, EventIngestion ingestion, TimeProvider timeProvider, ILogger<StorageWorker> logger)
    : BackgroundService
{
    // Has no slash, unlike the sources of the sensor, which therefore cannot use it.
    private static readonly EventSource s_source = EventSource.Local("secuvara-storage");

    // A flood of events can fill a lot within an hour.
    private static readonly TimeSpan s_interval = TimeSpan.FromMinutes(5);

    // Somebody has to act, but not every five minutes.
    private static readonly TimeSpan s_reminder = TimeSpan.FromDays(1);

    private DateTimeOffset? _reportedAt;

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

    internal async Task CheckAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        if (await limit.ApplyAsync(cancellationToken) is not { } use || now - _reportedAt < s_reminder)
        {
            return;
        }

        await ingestion.IngestAsync(s_source, position: null, [ToEvent(use, now)], cancellationToken);
        _reportedAt = now;
    }

    private static SecurityEvent ToEvent(StorageUse use, DateTimeOffset now)
    {
        var id = Guid.CreateVersion7();

        return new SecurityEvent
        {
            Id = id,
            Type = EventTypes.StorageNearlyFull,
            OccurredAtUtc = now,
            ObservedAtUtc = now,
            Source = s_source.Name,
            SourceRef = id.ToString(),
            Host = SensorDirectory.LocalName,
            Excerpt = string.Create(
                CultureInfo.InvariantCulture, $"Storage: {ToMegabytes(use.UsedBytes)} of {ToMegabytes(use.LimitBytes)} MB"),
        };
    }

    private static long ToMegabytes(long bytes) => bytes / (1024 * 1024);

    [LoggerMessage(Level = LogLevel.Error, Message = "The size of the database could not be checked. Trying again in five minutes.")]
    private partial void LogFailed(Exception exception);
}
