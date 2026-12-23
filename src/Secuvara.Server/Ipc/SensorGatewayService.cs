using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Detection;
using Secuvara.Application.Network;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Domain.Sensors;

namespace Secuvara.Server.Ipc;

internal sealed class SensorGatewayService(
    SensorMonitor monitor, EventIngestion ingestion, NetworkMonitor network, ISettingsStore settings, TimeProvider timeProvider) : SensorGateway.SensorGatewayBase
{
    private const int MaxSources = 50;

    public override Task<HeartbeatReply> SendHeartbeat(HeartbeatRequest request, ServerCallContext context)
    {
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

        monitor.RecordHeartbeat(version, [.. request.Sources.Select(MessageMapping.ToSourceHealth)]);

        return Task.FromResult(new HeartbeatReply
        {
            NextHeartbeatIn = SensorHealth.HeartbeatInterval.ToDuration(),
        });
    }

    public override async Task<GetPositionReply> GetPosition(GetPositionRequest request, ServerCallContext context)
    {
        SensorEventReader.ValidateSource(request.Source);
        var reply = new GetPositionReply();

        if (await ingestion.GetPositionAsync(request.Source, context.CancellationToken) is { } position)
        {
            reply.Position = position;
        }

        return reply;
    }

    public override async Task<SendEventsReply> SendEvents(SendEventsRequest request, ServerCallContext context)
    {
        var values = (await settings.GetAsync(context.CancellationToken)).Values;
        var trustedProxies = values.TrustedProxies.Select(TrustedNetwork.Parse).ToList();
        var events = SensorEventReader.Read(request, trustedProxies, timeProvider.GetUtcNow());
        await ingestion.IngestAsync(request.Source, request.Position, events, context.CancellationToken);
        return new SendEventsReply();
    }

    public override async Task<ReportNetworkReply> ReportNetwork(
        ReportNetworkRequest request, ServerCallContext context)
    {
        await network.ObserveAsync(
            SensorEventReader.Clean(request.Host), NeighborReader.Read(request), context.CancellationToken);
        return new ReportNetworkReply();
    }
}
