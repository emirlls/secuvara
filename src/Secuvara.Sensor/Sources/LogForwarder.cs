using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;

namespace Secuvara.Sensor.Sources;

/// <summary>Sends what the sources collect to the server. Sources do not affect each other.</summary>
internal sealed partial class LogForwarder(
    IEnumerable<ILogSource> sources,
    SensorGateway.SensorGatewayClient client,
    SourceStatusBoard board,
    TimeProvider timeProvider,
    ILogger<LogForwarder> logger) : BackgroundService
{
    // Whoever tries to log in chooses these texts. Without a limit, long ones could make a batch
    // too large for the server, and the sensor would be stuck on it.
    private const int MaxUserLength = 256;
    private const int MaxExcerptLength = 500;
    private const int MaxMethodLength = 20;
    private const int MaxTargetLength = 8000;
    private const int MaxHeaderLength = 500;

    private static readonly TimeSpan s_callTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_serverRetryDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_sourceRetryDelay = TimeSpan.FromSeconds(30);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(sources.Select(source => ForwardUntilStoppedAsync(source, stoppingToken)));

    private async Task ForwardUntilStoppedAsync(ILogSource source, CancellationToken stoppingToken)
    {
        board.Set(source.Name, SourceState.Starting);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = s_sourceRetryDelay;

            try
            {
                await ForwardAsync(source, stoppingToken);
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (RpcException exception) when (!IsRefusal(exception.StatusCode))
            {
                // The heartbeat already reports that the server is away.
                delay = s_serverRetryDelay;
            }
            catch (LogSourceException exception)
            {
                Report(source, exception.State, exception);
            }
            catch (Exception exception)
            {
                Report(source, SourceState.Failed, exception);
            }

            await Task.Delay(delay, timeProvider, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ForwardAsync(ILogSource source, CancellationToken stoppingToken)
    {
        var saved = await client.GetPositionAsync(
            new GetPositionRequest { Source = source.Name }, Options(stoppingToken));
        var position = saved.HasPosition ? saved.Position : null;

        await foreach (var batch in source.ReadAsync(position, stoppingToken))
        {
            Report(source, SourceState.Working);

            if (batch.Position == position && batch.Events.Count == 0)
            {
                continue;
            }

            var request = new SendEventsRequest
            {
                Source = source.Name,
                Host = Environment.MachineName,
                Position = batch.Position,
            };
            request.Events.AddRange(batch.Events.Select(ToMessage));
            await client.SendEventsAsync(request, Options(stoppingToken));
            position = batch.Position;
        }

        stoppingToken.ThrowIfCancellationRequested();
        throw new LogSourceException(SourceState.Failed, "The log ended unexpectedly.");
    }

    /// <summary>Whether the server received the events but could not accept them.</summary>
    private static bool IsRefusal(StatusCode status) =>
        status is StatusCode.InvalidArgument or StatusCode.ResourceExhausted or StatusCode.Unknown;

    private static CallOptions Options(CancellationToken cancellationToken) =>
        new(deadline: DateTime.UtcNow + s_callTimeout, cancellationToken: cancellationToken);

    private void Report(ILogSource source, SourceState state, Exception? exception = null)
    {
        if (!board.Set(source.Name, state))
        {
            return;
        }

        if (exception is null)
        {
            LogWorking(source.Name);
        }
        else if (state == SourceState.TurnedOff)
        {
            LogTurnedOff(source.Name);
        }
        else if (state == SourceState.NotConfigured)
        {
            LogNotConfigured(source.Name);
        }
        else
        {
            LogUnreadable(source.Name, state, exception);
        }
    }

    private static string Shorten(string text, int maxLength) => text.Length <= maxLength ? text : text[..maxLength];

    private static Event ToMessage(CollectedEvent collected)
    {
        var message = new Event
        {
            Type = collected.Type,
            OccurredAt = collected.OccurredAtUtc.ToTimestamp(),
            SourceRef = collected.SourceRef,
            Excerpt = Shorten(collected.Excerpt, MaxExcerptLength),
        };

        if (collected.SourceIp is not null)
        {
            message.SourceIp = collected.SourceIp;
        }

        if (collected.User is not null)
        {
            message.User = Shorten(collected.User, MaxUserLength);
        }

        if (collected.Target is not null)
        {
            message.Target = Shorten(collected.Target, MaxExcerptLength);
        }

        if (collected.File is not null)
        {
            message.File = Shorten(collected.File, MaxExcerptLength);
        }

        if (collected.Web is { } web)
        {
            message.Web = ToMessage(web);
        }

        return message;
    }

    private static WebRequest ToMessage(CollectedWebRequest web)
    {
        var message = new WebRequest
        {
            Method = Shorten(web.Method, MaxMethodLength),
            Target = Shorten(web.Target, MaxTargetLength),
            Status = web.Status,
        };

        if (web.UserAgent is not null)
        {
            message.UserAgent = Shorten(web.UserAgent, MaxHeaderLength);
        }

        if (web.ForwardedFor is { } forwarded)
        {
            // The end was written by the nearest proxy, the beginning by anybody.
            message.ForwardedFor = forwarded[Math.Max(0, forwarded.Length - MaxHeaderLength)..];
        }

        return message;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reading {Source}.")]
    private partial void LogWorking(string source);

    [LoggerMessage(Level = LogLevel.Information, Message = "There is nothing to read for {Source} on this machine.")]
    private partial void LogNotConfigured(string source);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The operating system does not write what {Source} needs. The README explains how to turn it on.")]
    private partial void LogTurnedOff(string source);

    [LoggerMessage(Level = LogLevel.Error, Message = "{Source} cannot be read ({State}). Retrying in the background.")]
    private partial void LogUnreadable(string source, SourceState state, Exception exception);
}
