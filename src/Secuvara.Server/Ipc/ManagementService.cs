using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Access;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Network;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Application.Users;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Server.Panel;

namespace Secuvara.Server.Ipc;

internal sealed class ManagementService(
    SensorMonitor monitor,
    ServerInfo server,
    PanelOptions panel,
    IIncidentReader incidents,
    RuleCatalog rules,
    SettingsAdministration settings,
    NetworkMonitor network,
    UserAdministration users,
    IUserAccounts accounts) : Management.ManagementBase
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
            : throw NotFound("incident");

    public override async Task<ListSettingsReply> ListSettings(ListSettingsRequest request, ServerCallContext context)
    {
        var values = (await settings.GetAsync(context.CancellationToken)).Values;

        return new ListSettingsReply
        {
            Settings =
            {
                SettingDefinition.All.Select(definition => new Setting
                {
                    Key = definition.Key,
                    Value = definition.Get(values),
                    Allowed = definition.Allowed,
                }),
            },
        };
    }

    public override async Task<ChangeSettingReply> ChangeSetting(
        ChangeSettingRequest request, ServerCallContext context)
    {
        var change = await settings.ChangeAsync(
            ToActor(request.SystemUser),
            new Dictionary<string, string> { [request.Key] = request.Value },
            seenVersion: null,
            context.CancellationToken);

        return change.Status switch
        {
            SettingsChangeStatus.Saved => new ChangeSettingReply { Result = ChangeResult.Saved },
            SettingsChangeStatus.Invalid => new ChangeSettingReply
            {
                Result = ChangeResult.Invalid,
                Allowed = SettingDefinition.Find(request.Key)!.Allowed,
            },
            _ => throw NotFound("setting"),
        };
    }

    public override async Task<ListRulesReply> ListRules(ListRulesRequest request, ServerCallContext context)
    {
        var disabled = (await settings.GetAsync(context.CancellationToken)).Values.DisabledRules;

        return new ListRulesReply
        {
            Rules =
            {
                rules.Rules.OrderBy(rule => rule.Id, StringComparer.Ordinal).Select(rule => new Rule
                {
                    Id = rule.Id,
                    Title = rules.Describe(rule.Id, request.Language).Title,
                    Severity = MessageMapping.ToMessage(rule.Severity),
                    IsEnabled = !disabled.Contains(rule.Id),
                }),
            },
        };
    }

    public override async Task<SetRuleEnabledReply> SetRuleEnabled(
        SetRuleEnabledRequest request, ServerCallContext context) =>
        await settings.SetRuleEnabledAsync(
            ToActor(request.SystemUser), request.Id, request.IsEnabled, context.CancellationToken)
            ? new SetRuleEnabledReply()
            : throw NotFound("rule");

    public override async Task<GetNetworkReply> GetNetwork(GetNetworkRequest request, ServerCallContext context)
    {
        var overview = await network.GetAsync(context.CancellationToken);

        return new GetNetworkReply
        {
            Devices = { overview.Devices.Select(MessageMapping.ToMessage) },
            Approvals =
            {
                overview.Approvals.Select(approval => new GatewayApproval
                {
                    Address = approval.Address,
                    Mac = approval.Mac,
                    ApprovedBy = approval.ApprovedBy,
                }),
            },
        };
    }

    public override async Task<GatewayApprovalReply> ApproveGateway(
        GatewayApprovalRequest request, ServerCallContext context) =>
        ToReply(await network.ApproveAsync(
            ToActor(request.SystemUser), request.Address, request.Mac, context.CancellationToken));

    public override async Task<GatewayApprovalReply> RevokeGateway(
        GatewayApprovalRequest request, ServerCallContext context) =>
        ToReply(await network.RevokeAsync(
            ToActor(request.SystemUser), request.Address, request.Mac, context.CancellationToken));

    public override async Task<CreateSetupCodeReply> CreateSetupCode(
        CreateSetupCodeRequest request, ServerCallContext context) => new()
        {
            Code = await users.CreateSetupCodeAsync(ToActor(request.SystemUser), context.CancellationToken),
            ValidFor = SetupCodes.Lifetime.ToDuration(),
            PanelAddress = panel.PublicAddress,
        };

    public override async Task<ListUsersReply> ListUsers(ListUsersRequest request, ServerCallContext context) => new()
    {
        Users =
        {
            (await users.ListAsync(context.CancellationToken)).Select(user => new User
            {
                Name = user.Name,
                Role = MessageMapping.ToMessage(user.Role),
                IsEnabled = user.IsEnabled,
                IsMfaEnabled = user.IsMfaEnabled,
            }),
        },
    };

    public override async Task<SetUserEnabledReply> SetUserEnabled(
        SetUserEnabledRequest request, ServerCallContext context)
    {
        if (await accounts.FindByNameAsync(request.Name) is not { } account)
        {
            throw NotFound("user");
        }

        var error = await users.SetEnabledAsync(
            ToActor(request.SystemUser), account.Id, request.IsEnabled, context.CancellationToken);
        return new SetUserEnabledReply { IsSaved = error == UserError.None };
    }

    public override async Task<ResetMfaReply> ResetMfa(ResetMfaRequest request, ServerCallContext context) =>
        await users.ResetMfaAsync(
            ToActor(request.SystemUser),
            await accounts.FindByNameAsync(request.Name),
            context.CancellationToken) == UserError.None
            ? new ResetMfaReply()
            : throw NotFound("user");

    private static GatewayApprovalReply ToReply(ApprovalResult result) => result switch
    {
        ApprovalResult.Saved => new GatewayApprovalReply { Result = ChangeResult.Saved },
        ApprovalResult.InvalidMac => new GatewayApprovalReply { Result = ChangeResult.Invalid },
        _ => throw NotFound("gateway"),
    };

    private static Actor ToActor(string systemUser) => Actor.FromCommandLine(SensorEventReader.Clean(systemUser));

    private static RpcException NotFound(string what) => new(new Status(StatusCode.NotFound, $"There is no such {what}."));
}
