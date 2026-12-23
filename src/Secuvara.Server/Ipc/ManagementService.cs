using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Sensors;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Server.Ipc;

internal sealed class ManagementService(
    SensorMonitor monitor, ServerInfo server, IIncidentReader incidents, RuleCatalog rules) : Management.ManagementBase
{
    private const int MaxIncidents = 1000;

    public override Task<GetStatusReply> GetStatus(GetStatusRequest request, ServerCallContext context) =>
        Task.FromResult(new GetStatusReply
        {
            Server = new ServerStatus
            {
                Version = server.Version,
                StartedAt = server.StartedAtUtc.ToTimestamp(),
            },
            Sensor = MessageMapping.ToMessage(monitor.GetStatus()),
        });

    public override async Task<ListIncidentsReply> ListIncidents(
        ListIncidentsRequest request, ServerCallContext context)
    {
        var found = await incidents.ListAsync(Math.Clamp(request.Limit, 1, MaxIncidents), context.CancellationToken);

        return new ListIncidentsReply
        {
            Incidents =
            {
                found.Select(summary => MessageMapping.ToMessage(
                    summary.Incident, rules.Describe(summary.RuleIds[0], request.Language).Title)),
            },
        };
    }

    public override async Task<Contracts.Ipc.V1.IncidentDetails> GetIncident(
        GetIncidentRequest request, ServerCallContext context) =>
        await incidents.FindAsync(request.Id, context.CancellationToken) is { } details
            ? MessageMapping.ToMessage(details, rules, request.Language)
            : throw new RpcException(new Status(StatusCode.NotFound, "There is no such incident."));
}
