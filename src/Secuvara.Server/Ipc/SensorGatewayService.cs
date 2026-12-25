using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Blocking;
using Secuvara.Application.Detection;
using Secuvara.Application.Network;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Sensors;
using Secuvara.Server.Sensors;

namespace Secuvara.Server.Ipc;

internal sealed class SensorGatewayService(
    SensorDirectory directory,
    SensorMonitor monitor,
    EventIngestion ingestion,
    NetworkMonitor network,
    AddressBlocks blocks,
    ISettingsStore settings,
    TimeProvider timeProvider) : SensorGateway.SensorGatewayBase
{
    private const int MaxSources = 50;

    public override async Task<HeartbeatReply> SendHeartbeat(HeartbeatRequest request, ServerCallContext context)
    {
        var caller = SensorCaller.Of(context, directory);

        if (!SoftwareVersion.TryParse(request.SensorVersion, out var version))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "The sensor version is not valid."));
        }

        if (request.Sources.Count > MaxSources)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "There are too many sources."));
        }

        foreach (var source in request.Sources)
        {
            SensorEventReader.ValidateSource(source.Name);
        }

        var blocking = BlockMapping.Read(request, caller.IsLocal ? null : context.GetHttpContext().Connection.RemoteIpAddress);
        monitor.RecordHeartbeat(
            caller.SensorId,
            version,
            [.. request.Sources.Select(MessageMapping.ToSourceHealth)],
            SensorEventReader.ReadTime(request.SentAt),
            blocking);

        var reply = new HeartbeatReply { NextHeartbeatIn = SensorHealth.HeartbeatInterval.ToDuration() };

        if (blocking.State != Domain.Sensors.BlockingState.NotAllowed)
        {
            var now = timeProvider.GetUtcNow();
            reply.Blocks.AddRange((await blocks.ListActiveAsync(context.CancellationToken))
                .Select(block => BlockMapping.ToOrder(block, now)));
        }

        return reply;
    }

    public override async Task<GetPositionReply> GetPosition(GetPositionRequest request, ServerCallContext context)
    {
        var caller = SensorCaller.Of(context, directory);
        SensorEventReader.ValidateSource(request.Source);
        var reply = new GetPositionReply();

        if (await ingestion.GetPositionAsync(
            new EventSource(caller.SensorId, request.Source), context.CancellationToken) is { } position)
        {
            reply.Position = position;
        }

        return reply;
    }

    public override async Task<SendEventsReply> SendEvents(SendEventsRequest request, ServerCallContext context)
    {
        var caller = SensorCaller.Of(context, directory);
        var values = (await settings.GetAsync(context.CancellationToken)).Values;
        var trustedProxies = values.TrustedProxies.Select(TrustedNetwork.Parse).ToList();
        var events = SensorEventReader.Read(request, caller, trustedProxies, timeProvider.GetUtcNow());
        await RefuseTooManyAsync(ingestion.IngestAsync(
            new EventSource(caller.SensorId, request.Source), request.Position, events, context.CancellationToken));
        return new SendEventsReply();
    }

    public override async Task<ReportNetworkReply> ReportNetwork(
        ReportNetworkRequest request, ServerCallContext context)
    {
        var caller = SensorCaller.Of(context, directory);
        await RefuseTooManyAsync(network.ObserveAsync(
            caller.SensorId, caller.NameOr(request.Host), NeighborReader.Read(request), context.CancellationToken));
        return new ReportNetworkReply();
    }

    private static async Task RefuseTooManyAsync(Task ingestion)
    {
        try
        {
            await ingestion;
        }
        catch (EventLimitException exception)
        {
            throw new RpcException(new Status(StatusCode.ResourceExhausted, exception.Message));
        }
    }
}
