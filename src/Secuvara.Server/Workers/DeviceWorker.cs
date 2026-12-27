using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Secuvara.Application.Detection;
using Secuvara.Contracts.Startup;
using Secuvara.Domain.Events;
using Secuvara.Server.Devices;

namespace Secuvara.Server.Workers;

/// <summary>Receives what routers and firewalls send (syslog over UDP), if the startup file says so.</summary>
internal sealed partial class DeviceWorker(
    DeviceListening listening,
    DeviceDirectory directory,
    EventIngestion ingestion,
    TimeProvider timeProvider,
    ILogger<DeviceWorker> logger) : BackgroundService
{
    private const int MaxDatagram = 65_535;
    private const int MaxMessageLength = 4_000;
    private const int MaxWaiting = 10_000;
    private const int MaxBatch = 500;
    private const int MaxNamedStrangers = 20;
    private const int ReceiveBuffer = 1024 * 1024;

    private static readonly TimeSpan s_retryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan s_saveRetryDelay = TimeSpan.FromSeconds(5);

    // Nobody waits for an answer, so what does not fit is lost. The newest messages matter most.
    private readonly Channel<(string Device, string Message, DateTimeOffset At)> _waiting =
        Channel.CreateBounded<(string, string, DateTimeOffset)>(
            new BoundedChannelOptions(MaxWaiting) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    private readonly ConcurrentDictionary<IPAddress, bool> _strangers = new();
    private readonly TaskCompletionSource<int> _port = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The port that was opened, which the system chooses when the startup file says 0.</summary>
    public Task<int> Port => _port.Task;

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(ListenUntilStoppedAsync(stoppingToken), SaveUntilStoppedAsync(stoppingToken));

    private async Task ListenUntilStoppedAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ListenAsync(stoppingToken);
            }
            catch (SocketException exception)
            {
                LogNotListening(listening.Endpoint, exception);
            }
            finally
            {
                directory.IsListening = false;
            }

            await Task.Delay(s_retryDelay, timeProvider, stoppingToken);
        }
    }

    private async Task ListenAsync(CancellationToken stoppingToken)
    {
        using var socket = new Socket(listening.Endpoint.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        socket.ReceiveBufferSize = ReceiveBuffer;

        if (listening.Endpoint.Address.Equals(IPAddress.IPv6Any))
        {
            // Every address of this machine means the IPv4 ones, too.
            socket.DualMode = true;
        }

        socket.Bind(listening.Endpoint);
        directory.IsListening = true;
        _port.TrySetResult(((IPEndPoint)socket.LocalEndPoint!).Port);
        LogListening(socket.LocalEndPoint!);

        var buffer = new byte[MaxDatagram];
        var anybody = new IPEndPoint(
            listening.Endpoint.AddressFamily == AddressFamily.InterNetwork ? IPAddress.Any : IPAddress.IPv6Any, 0);

        while (true)
        {
            var received = await socket.ReceiveFromAsync(buffer, anybody, stoppingToken);
            var sender = ((IPEndPoint)received.RemoteEndPoint).Address;
            Receive(sender.IsIPv4MappedToIPv6 ? sender.MapToIPv4() : sender, buffer.AsSpan(0, received.ReceivedBytes));
        }
    }

    private void Receive(IPAddress address, ReadOnlySpan<byte> datagram)
    {
        var now = timeProvider.GetUtcNow();

        if (directory.RecordMessage(address, now) is not { } device)
        {
            // Helps whoever wrote a wrong address into the startup file, without filling the log.
            if (_strangers.Count < MaxNamedStrangers && _strangers.TryAdd(address, true))
            {
                LogStranger(address);
            }

            return;
        }

        var text = Encoding.UTF8.GetString(datagram[..Math.Min(datagram.Length, MaxMessageLength)]);
        _waiting.Writer.TryWrite((device, text.TrimEnd('\0', '\r', '\n', ' '), now));
    }

    private async Task SaveUntilStoppedAsync(CancellationToken stoppingToken)
    {
        var reader = new DeviceEvents();

        while (await _waiting.Reader.WaitToReadAsync(stoppingToken))
        {
            List<SecurityEvent> events = [];

            for (var i = 0; i < MaxBatch && _waiting.Reader.TryRead(out var waiting); i++)
            {
                if (reader.Read(waiting.Device, waiting.Message, waiting.At) is { } found)
                {
                    events.Add(found);
                }
            }

            if (events.Count > 0)
            {
                await SaveAsync(events, stoppingToken);
            }
        }
    }

    // The database may be busy for a moment. Until it is saved, newer messages wait.
    private async Task SaveAsync(List<SecurityEvent> events, CancellationToken stoppingToken)
    {
        while (true)
        {
            try
            {
                await ingestion.IngestAsync(EventSource.Local(DeviceEvents.Source), position: null, events, stoppingToken);
                return;
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogNotSaved(exception);
                await Task.Delay(s_saveRetryDelay, timeProvider, stoppingToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Waiting for messages of network devices on {Endpoint}.")]
    private partial void LogListening(EndPoint endpoint);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cannot listen for network devices on {Endpoint}. Trying again.")]
    private partial void LogNotListening(EndPoint endpoint, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignored a message of {Address}, which is not in the list 'devices.from' of secuvara.json.")]
    private partial void LogStranger(IPAddress address);

    [LoggerMessage(Level = LogLevel.Error, Message = "Messages of network devices could not be saved. Trying again.")]
    private partial void LogNotSaved(Exception exception);
}
