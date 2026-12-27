using System.Diagnostics;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Secuvara.Application.Access;
using Secuvara.Application.Backups;
using Secuvara.Application.Blocking;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Network;
using Secuvara.Application.Reports;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Application.Threats;
using Secuvara.Application.Updates;
using Secuvara.Application.Users;
using Secuvara.Application.Webhooks;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Startup;
using Secuvara.Server.Devices;
using Secuvara.Server.Panel;
using Secuvara.Server.Sensors;

namespace Secuvara.Server.Ipc;

internal sealed class ManagementService(
    SensorDirectory directory,
    SensorAdministration sensors,
    DeviceDirectory devices,
    JoinCodes joinCodes,
    ServerInfo server,
    PanelOptions panel,
    IIncidentReader incidents,
    RuleCatalog rules,
    RuleAdministration ruleAdministration,
    IRuleValidator ruleValidator,
    StorageLimit storage,
    SettingsAdministration settings,
    NetworkMonitor network,
    MailAdministration mail,
    RecipientAdministration recipients,
    WebhookAdministration webhooks,
    ThreatListAdministration threatLists,
    AddressBlocks blocks,
    SecurityReports reports,
    Pentests pentests,
    PentestReport pentestReport,
    SelfTests selfTests,
    BackupCreation backups,
    UpdateCheck updates,
    UserAdministration users,
    IUserAccounts accounts,
    TimeProvider timeProvider) : Management.ManagementBase
{
    private const int MaxIncidents = 1000;
    private const int BackupPartBytes = 256 * 1024;

    public override async Task<GetStatusReply> GetStatus(GetStatusRequest request, ServerCallContext context)
    {
        var machines = directory.GetMachines();
        var use = await storage.GetUseAsync(context.CancellationToken);

        var status = new ServerStatus
        {
            Version = server.Version,
            StartedAt = server.StartedAtUtc.ToTimestamp(),
            ReleasesPage = UpdateCheck.Page.ToString(),
        };

        if (updates.Newer is { } newer)
        {
            status.NewerVersion = newer.ToString();
        }

        return new GetStatusReply
        {
            Server = status,
            Sensor = MessageMapping.ToMessage(machines.Single(machine => machine.IsLocal).Status),
            Joined =
            {
                machines.Where(machine => !machine.IsLocal).Select(machine => new Contracts.Ipc.V1.JoinedSensor
                {
                    Name = machine.Name,
                    Status = MessageMapping.ToMessage(machine.Status),
                    JoinedAt = machine.JoinedAtUtc?.ToTimestamp(),
                }),
            },
            Devices =
            {
                devices.GetDevices().Select(device => new Contracts.Ipc.V1.DeviceStatus
                {
                    Name = device.Name,
                    Address = device.Address,
                    LastMessageAt = device.LastMessageAtUtc?.ToTimestamp(),
                    IsListening = devices.IsListening,
                }),
            },
            Storage = new StorageStatus { UsedBytes = use.UsedBytes, LimitBytes = use.LimitBytes },
        };
    }

    public override Task<CreateJoinCodeReply> CreateJoinCode(
        CreateJoinCodeRequest request, ServerCallContext context) => Task.FromResult(
        MessageMapping.ToMessage(joinCodes.Create(ToActor(request.SystemUser), request.Name), joinCodes.Port));

    public override async Task<RevokeSensorReply> RevokeSensor(
        RevokeSensorRequest request, ServerCallContext context) =>
        directory.FindId(request.Name) is { } id
        && await sensors.RevokeAsync(ToActor(request.SystemUser), id, context.CancellationToken)
            ? new RevokeSensorReply()
            : throw NotFound("sensor");

    public override async Task<ListIncidentsReply> ListIncidents(
        ListIncidentsRequest request, ServerCallContext context)
    {
        var found = await incidents.ListAsync(Math.Clamp(request.Limit, 1, MaxIncidents), context.CancellationToken);

        return new ListIncidentsReply
        {
            Incidents =
            {
                found.Select(summary => MessageMapping.ToMessage(
                    summary.Incident, rules.Describe(summary.RuleIds[0], request.Language).Title, summary.Pentest)),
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
        var (values, version) = await settings.GetAsync(context.CancellationToken);

        return new ListSettingsReply
        {
            Version = version,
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

    public override async Task<ChangeSettingsReply> ChangeSettings(
        ChangeSettingsRequest request, ServerCallContext context)
    {
        var change = await settings.ChangeAsync(
            ToActor(request.SystemUser), request.Values, request.Version, context.CancellationToken);

        return new ChangeSettingsReply
        {
            Result = change.Status switch
            {
                SettingsChangeStatus.Saved => ChangeResult.Saved,
                SettingsChangeStatus.Invalid => ChangeResult.Invalid,
                SettingsChangeStatus.Unknown => ChangeResult.Unknown,
                SettingsChangeStatus.Conflict => ChangeResult.Conflict,
                _ => throw new UnreachableException(),
            },
            Key = change.Key ?? string.Empty,
            Allowed = change.Key is { } key ? SettingDefinition.Find(key)?.Allowed ?? string.Empty : string.Empty,
        };
    }

    public override async Task<ListRulesReply> ListRules(ListRulesRequest request, ServerCallContext context) => new()
    {
        Rules =
        {
            (await ruleAdministration.ListAsync(context.CancellationToken)).Select(status =>
                RuleMapping.ToMessage(status, rules.Describe(status.Rule.Id, request.Language).Title)),
        },
    };

    public override Task<ValidateRuleReply> ValidateRule(ValidateRuleRequest request, ServerCallContext context) =>
        Task.FromResult(new ValidateRuleReply { Problem = ruleValidator.FindProblem(request.Content) ?? string.Empty });

    public override async Task<RuleChangeReply> SetRuleEnabled(
        SetRuleEnabledRequest request, ServerCallContext context) =>
        ToReply(await ruleAdministration.SetEnabledAsync(
            ToActor(request.SystemUser), request.Id, request.IsEnabled, context.CancellationToken));

    public override async Task<RuleChangeReply> SetRuleThreshold(
        SetRuleThresholdRequest request, ServerCallContext context) =>
        ToReply(await ruleAdministration.SetThresholdAsync(
            ToActor(request.SystemUser),
            request.Id,
            RuleMapping.ToThreshold(request.Threshold),
            context.CancellationToken));

    public override async Task<ListRuleExceptionsReply> ListRuleExceptions(
        ListRuleExceptionsRequest request, ServerCallContext context)
    {
        var now = timeProvider.GetUtcNow();

        return new ListRuleExceptionsReply
        {
            Exceptions =
            {
                (await ruleAdministration.ListExceptionsAsync(context.CancellationToken))
                    .Select(exception => RuleMapping.ToMessage(exception, now)),
            },
        };
    }

    public override async Task<RuleChangeReply> AddRuleException(
        AddRuleExceptionRequest request, ServerCallContext context) =>
        ToReply(await ruleAdministration.AddExceptionAsync(
            ToActor(request.SystemUser), RuleMapping.ToValues(request.Exception), context.CancellationToken));

    public override async Task<RuleChangeReply> RemoveRuleException(
        RemoveRuleExceptionRequest request, ServerCallContext context) =>
        ToReply(await ruleAdministration.RemoveExceptionAsync(
            ToActor(request.SystemUser), request.Id, context.CancellationToken));

    public override async Task<GetNetworkReply> GetNetwork(GetNetworkRequest request, ServerCallContext context)
    {
        var overview = await network.GetAsync(context.CancellationToken);

        return new GetNetworkReply
        {
            Devices = { overview.Devices.Select(device => MessageMapping.ToMessage(device, directory)) },
            Approvals =
            {
                overview.Approvals.Select(approval =>
                {
                    var message = new GatewayApproval
                    {
                        Address = approval.Address,
                        Mac = approval.Mac,
                        ApprovedBy = approval.ApprovedBy,
                    };

                    if (directory.FindName(approval.SensorId) is { } host)
                    {
                        message.Host = host;
                    }

                    return message;
                }),
            },
        };
    }

    public override async Task<GatewayApprovalReply> ApproveGateway(
        GatewayApprovalRequest request, ServerCallContext context) =>
        ToReply(await network.ApproveAsync(
            ToActor(request.SystemUser), FindSensor(request), request.Address, request.Mac, context.CancellationToken));

    public override async Task<GatewayApprovalReply> RevokeGateway(
        GatewayApprovalRequest request, ServerCallContext context) =>
        ToReply(await network.RevokeAsync(
            ToActor(request.SystemUser), FindSensor(request), request.Address, request.Mac, context.CancellationToken));

    public override async Task<GetMailReply> GetMail(GetMailRequest request, ServerCallContext context)
    {
        var status = await mail.GetStatusAsync(context.CancellationToken);

        return new GetMailReply
        {
            IsConfigured = status.IsConfigured,
            HasPassword = status.HasPassword,
            IsEncrypted = status.IsEncrypted,
            Waiting = status.Counts.Waiting,
            Failed = status.Counts.Failed,
            Mails = { (await mail.ListMailsAsync(context.CancellationToken)).Select(MailMapping.ToMessage) },
            Recipients = { (await recipients.ListAsync(context.CancellationToken)).Select(MailMapping.ToMessage) },
        };
    }

    public override async Task<SetMailPasswordReply> SetMailPassword(
        SetMailPasswordRequest request, ServerCallContext context)
    {
        var actor = ToActor(request.SystemUser);

        if (request.Password.Length == 0)
        {
            await mail.RemovePasswordAsync(actor, context.CancellationToken);
            return new SetMailPasswordReply { Result = ChangeResult.Saved };
        }

        return new SetMailPasswordReply
        {
            Result = await mail.SetPasswordAsync(actor, request.Password, context.CancellationToken)
                ? ChangeResult.Saved
                : ChangeResult.Invalid,
        };
    }

    public override async Task<SendTestMailReply> SendTestMail(SendTestMailRequest request, ServerCallContext context) =>
        MailMapping.ToMessage(await mail.SendTestAsync(request.Address, request.Language, context.CancellationToken));

    public override async Task<SaveRecipientReply> SaveRecipient(
        SaveRecipientRequest request, ServerCallContext context) => new()
        {
            Result = MailMapping.ToMessage(await recipients.SaveAsync(
                ToActor(request.SystemUser),
                MailMapping.ToValues(request.Recipient ?? new Recipient()),
                context.CancellationToken)),
        };

    public override async Task<RemoveRecipientReply> RemoveRecipient(
        RemoveRecipientRequest request, ServerCallContext context) =>
        await recipients.RemoveAsync(ToActor(request.SystemUser), request.Address, context.CancellationToken)
            ? new RemoveRecipientReply()
            : throw NotFound("recipient");

    public override async Task<ListWebhooksReply> ListWebhooks(ListWebhooksRequest request, ServerCallContext context) =>
        new() { Webhooks = { (await webhooks.ListAsync(context.CancellationToken)).Select(WebhookMapping.ToMessage) } };

    public override async Task<SaveWebhookReply> SaveWebhook(SaveWebhookRequest request, ServerCallContext context) => new()
    {
        Result = WebhookMapping.ToMessage(await webhooks.SaveAsync(
            ToActor(request.SystemUser),
            WebhookMapping.ToValues(request.Webhook ?? new Webhook(), request.Address),
            context.CancellationToken)),
    };

    public override async Task<RemoveWebhookReply> RemoveWebhook(RemoveWebhookRequest request, ServerCallContext context) =>
        await webhooks.RemoveAsync(ToActor(request.SystemUser), request.Name, context.CancellationToken)
            ? new RemoveWebhookReply()
            : throw NotFound("webhook");

    public override async Task<SendTestWebhookReply> SendTestWebhook(
        SendTestWebhookRequest request, ServerCallContext context) =>
        await webhooks.SendTestAsync(request.Name, context.CancellationToken) is { } result
            ? WebhookMapping.ToMessage(result)
            : throw NotFound("webhook");

    public override async Task<ListThreatListsReply> ListThreatLists(
        ListThreatListsRequest request, ServerCallContext context) =>
        new() { Lists = { (await threatLists.ListAsync(context.CancellationToken)).Select(ThreatListMapping.ToMessage) } };

    public override async Task<SaveThreatListReply> SaveThreatList(
        SaveThreatListRequest request, ServerCallContext context) => ThreatListMapping.ToMessage(await threatLists.SaveAsync(
            ToActor(request.SystemUser), request.Name, request.Address, context.CancellationToken));

    public override async Task<UpdateThreatListReply> UpdateThreatList(
        UpdateThreatListRequest request, ServerCallContext context) =>
        await threatLists.UpdateAsync(request.Name, context.CancellationToken) is { } list
            ? new UpdateThreatListReply { List = ThreatListMapping.ToMessage(list) }
            : throw NotFound("threat list");

    public override async Task<RemoveThreatListReply> RemoveThreatList(
        RemoveThreatListRequest request, ServerCallContext context) =>
        await threatLists.RemoveAsync(ToActor(request.SystemUser), request.Name, context.CancellationToken)
            ? new RemoveThreatListReply()
            : throw NotFound("threat list");

    public override async Task<ListBlocksReply> ListBlocks(ListBlocksRequest request, ServerCallContext context) => new()
    {
        Machines = { directory.GetMachines().Select(BlockMapping.ToMessage) },
        Blocks =
        {
            (await blocks.ListActiveAsync(context.CancellationToken))
                .Select(block => BlockMapping.ToMessage(block, blocks.FindMachines(block))),
        },
    };

    public override async Task<AddBlockReply> AddBlock(AddBlockRequest request, ServerCallContext context) => new()
    {
        Result = BlockMapping.ToMessage(await blocks.AddAsync(
            ToActor(request.SystemUser),
            request.Address,
            TimeSpan.FromHours(request.Hours),
            incidentId: null,
            askedFrom: null,
            context.CancellationToken)),
        HasMachines = directory.GetMachines().Any(machine =>
            BlockMapping.ToMessage(machine) is { IsConnected: true, State: BlockingState.Working }),
    };

    public override async Task<RemoveBlockReply> RemoveBlock(RemoveBlockRequest request, ServerCallContext context) =>
        await blocks.RemoveAsync(ToActor(request.SystemUser), request.Address, context.CancellationToken)
            ? new RemoveBlockReply()
            : throw NotFound("block");

    public override async Task<GenerateReportReply> GenerateReport(
        GenerateReportRequest request, ServerCallContext context) =>
        reports.LastDays(request.Days) is { } period
            ? new GenerateReportReply
            {
                Content = await reports.ExportAsync(
                    ToActor(request.SystemUser),
                    period,
                    request.Format == Contracts.Ipc.V1.ReportFormat.Csv
                        ? Application.Reports.ReportFormat.Csv
                        : Application.Reports.ReportFormat.Html,
                    request.Language,
                    MailMapping.ToDetail(request.Detail),
                    context.CancellationToken),
            }
            : throw new RpcException(new Status(StatusCode.InvalidArgument, "The number of days is not allowed."));

    public override async Task<ListPentestsReply> ListPentests(
        ListPentestsRequest request, ServerCallContext context) => new()
        {
            Pentests = { (await pentests.ListAsync(context.CancellationToken)).Select(TestingMapping.ToMessage) },
        };

    public override async Task<CreatePentestReply> CreatePentest(
        CreatePentestRequest request, ServerCallContext context)
    {
        if (request.Pentest is not { StartsAt: not null, EndsAt: not null } wanted)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "The test has no start or no end."));
        }

        var change = await pentests.SaveAsync(
            ToActor(request.SystemUser), id: null, TestingMapping.ToValues(wanted), context.CancellationToken);
        return new CreatePentestReply { Error = TestingMapping.ToMessage(change.Error), Id = change.Id };
    }

    public override async Task<RemovePentestReply> RemovePentest(
        RemovePentestRequest request, ServerCallContext context) =>
        await pentests.RemoveAsync(ToActor(request.SystemUser), request.Id, context.CancellationToken)
            ? new RemovePentestReply()
            : throw NotFound("test");

    public override async Task<ImportPentestActionsReply> ImportPentestActions(
        ImportPentestActionsRequest request, ServerCallContext context)
    {
        var import = await pentests.ImportAsync(
            ToActor(request.SystemUser), request.Id, request.Text, context.CancellationToken);
        return import.Error == Application.Testing.PentestError.NotFound
            ? throw NotFound("test")
            : TestingMapping.ToMessage(import);
    }

    public override async Task<PentestDetails> GetPentest(GetPentestRequest request, ServerCallContext context) =>
        await pentests.JudgeAsync(request.Id, context.CancellationToken) is { } result
            ? TestingMapping.ToMessage(result, pentestReport.Create(result, request.Language))
            : throw NotFound("test");

    public override async Task<SelfTest> StartSelfTest(StartSelfTestRequest request, ServerCallContext context) =>
        TestingMapping.ToMessage(
            await selfTests.StartAsync(ToActor(request.SystemUser), context.CancellationToken));

    public override async Task<SelfTest> RecordSelfTest(RecordSelfTestRequest request, ServerCallContext context) =>
        await selfTests.RecordAsync(
            request.Id, TestingMapping.ToTraces(request.Traces), context.CancellationToken) is { } status
            ? TestingMapping.ToMessage(status)
            : throw NotFound("self-test");

    public override async Task<SelfTest> GetSelfTest(GetSelfTestRequest request, ServerCallContext context) =>
        await selfTests.FindLatestAsync(context.CancellationToken) is { } status
            ? TestingMapping.ToMessage(status)
            : throw NotFound("self-test");

    public override async Task CreateBackup(
        CreateBackupRequest request, IServerStreamWriter<BackupPart> responseStream, ServerCallContext context)
    {
        await using var backup = await backups.CreateAsync(ToActor(request.SystemUser), context.CancellationToken);
        var buffer = new byte[BackupPartBytes];

        while (await backup.ReadAsync(buffer, context.CancellationToken) is > 0 and var length)
        {
            await responseStream.WriteAsync(
                new BackupPart { Content = ByteString.CopyFrom(buffer, 0, length) }, context.CancellationToken);
        }
    }

    public override async Task<CreateSetupCodeReply> CreateSetupCode(
        CreateSetupCodeRequest request, ServerCallContext context) => new()
        {
            Code = await users.CreateSetupCodeAsync(ToActor(request.SystemUser), context.CancellationToken),
            ValidFor = SetupCodes.Lifetime.ToDuration(),
            PanelAddress = panel.PublicAddress,
        };

    public override async Task<CreateUserReply> CreateUser(CreateUserRequest request, ServerCallContext context) => new()
    {
        Error = await users.CreateAsync(
            ToActor(request.SystemUser),
            request.Name,
            request.Password,
            MessageMapping.ToRole(request.Role),
            context.CancellationToken) switch
        {
            UserError.None => CreateUserError.None,
            UserError.InvalidName => CreateUserError.InvalidName,
            UserError.NameTaken => CreateUserError.NameTaken,
            UserError.WeakPassword => CreateUserError.WeakPassword,
            _ => throw new UnreachableException(),
        },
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

    private long FindSensor(GatewayApprovalRequest request) =>
        !request.HasHost ? Domain.Sensors.JoinedSensor.LocalId
            : directory.FindId(request.Host) ?? throw NotFound("gateway");

    private static GatewayApprovalReply ToReply(ApprovalResult result) => result switch
    {
        ApprovalResult.Saved => new GatewayApprovalReply { Result = ChangeResult.Saved },
        ApprovalResult.InvalidMac => new GatewayApprovalReply { Result = ChangeResult.Invalid },
        _ => throw NotFound("gateway"),
    };

    private static Actor ToActor(string systemUser) => Actor.FromCommandLine(SensorEventReader.Clean(systemUser));

    private static RuleChangeReply ToReply(RuleChange change) => change == RuleChange.NotFound
        ? throw NotFound("rule")
        : new RuleChangeReply { Error = RuleMapping.ToMessage(change) };

    private static RpcException NotFound(string what) => new(new Status(StatusCode.NotFound, $"There is no such {what}."));
}
