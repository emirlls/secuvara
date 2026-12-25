using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Contracts.Startup;

namespace Secuvara.Cli.Commands;

/// <summary>Blocks addresses, and decides whether this machine takes part.</summary>
internal static class BlockCommand
{
    private const int SchemaVersion = 1;
    private const int DefaultHours = 24;
    private const int MaxHours = 24 * 30;

    public static Command Create(IpcEndpoint endpoint, LocalMachine machine) => new("block", Text.BlockDescription)
    {
        CreateEnable(machine),
        CreateDisable(machine),
        CreateList(endpoint),
        CreateAdd(endpoint),
        CreateRemove(endpoint),
    };

    private static Command CreateEnable(LocalMachine machine)
    {
        var yes = Confirmation.CreateOption();
        var command = new Command("enable", Text.BlockEnableDescription) { yes };

        command.SetAction((result, _) => LocalCall.RunAsync(result, async () =>
        {
            await Confirmation.RequireAsync(result, yes, machine, Text.ConfirmBlockEnable);

            BlockingConsent.Give(machine.BlockingConsentFile);
            machine.Services.AllowBlocking(ServiceNames.Sensor);
            RestartSensor(machine);

            await result.InvocationConfiguration.Output.WriteLineAsync(Text.BlockEnabled);
            return ExitCode.Success;
        }));

        return command;
    }

    private static Command CreateDisable(LocalMachine machine)
    {
        var command = new Command("disable", Text.BlockDisableDescription);

        command.SetAction((result, _) => LocalCall.RunAsync(result, async () =>
        {
            // When it stops, the sensor needs its rights once more to remove the blocks.
            machine.Services.Stop(ServiceNames.Sensor);
            BlockingConsent.Withdraw(machine.BlockingConsentFile);
            machine.Services.DenyBlocking(ServiceNames.Sensor);
            machine.Services.Start(ServiceNames.Sensor);

            await result.InvocationConfiguration.Output.WriteLineAsync(Text.BlockDisabled);
            return ExitCode.Success;
        }));

        return command;
    }

    private static Command CreateList(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("list", Text.BlockListDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.ListBlocksAsync(new ListBlocksRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateAdd(IpcEndpoint endpoint)
    {
        var address = CreateAddress();
        var hours = new Option<int>("--hours")
        {
            Description = Text.BlockHoursDescription(MaxHours),
            DefaultValueFactory = _ => DefaultHours,
        };
        var command = new Command("add", Text.BlockAddDescription) { address, hours };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.AddBlockAsync(
                new AddBlockRequest
                {
                    SystemUser = Caller.SystemUser,
                    Address = result.GetRequiredValue(address),
                    Hours = result.GetValue(hours),
                },
                options),
            reply => reply.Result switch
            {
                AddBlockResult.Added => reply.HasMachines ? Text.BlockAdded : Text.BlockAddedNowhere,
                AddBlockResult.InvalidAddress => throw Invalid(Text.BlockInvalidAddress),
                AddBlockResult.InvalidDuration => throw Invalid(Text.BlockHoursDescription(MaxHours)),
                AddBlockResult.Internal => throw Invalid(Text.BlockInternal),
                AddBlockResult.Own => throw Invalid(Text.BlockOwn),
                AddBlockResult.Trusted => throw Invalid(Text.BlockTrusted),
                _ => throw Invalid(Text.BlockTooMany),
            },
            cancellationToken));

        return command;
    }

    private static Command CreateRemove(IpcEndpoint endpoint)
    {
        var address = CreateAddress();
        var command = new Command("remove", Text.BlockRemoveDescription) { address };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.RemoveBlockAsync(
                new RemoveBlockRequest { SystemUser = Caller.SystemUser, Address = result.GetRequiredValue(address) }, options),
            _ => Text.BlockRemoved,
            cancellationToken,
            notFound: Text.BlockNotFound(result.GetRequiredValue(address))));

        return command;
    }

    private static Argument<string> CreateAddress() => new("address") { Description = Text.BlockAddressDescription };

    private static RefusedException Invalid(string message) => new(ExitCode.InvalidValue, message);

    // It looks only when it starts whether it may block addresses.
    private static void RestartSensor(LocalMachine machine)
    {
        machine.Services.Stop(ServiceNames.Sensor);
        machine.Services.Start(ServiceNames.Sensor);
    }

    private static string Describe(ListBlocksReply reply) => Layout.Lines([
        Layout.Table([
            [Text.BlockMachine, Text.BlockState],
            .. reply.Machines.Select(machine => new[] { machine.Name, Describe(machine) }),
        ]),
        string.Empty,
        reply.Blocks.Count == 0
            ? Text.NoBlocks
            : Layout.Table([
                [Text.Address, Text.BlockUntil, Text.BlockBy, Text.BlockInForce],
                .. reply.Blocks.Select(block => new[]
                {
                    block.Address,
                    LocalTime.Format(block.ExpiresAt),
                    block.CreatedBy,
                    block.Machines.Count == 0 ? Text.BlockNowhere : string.Join(", ", block.Machines),
                }),
            ]),
    ]);

    private static string Describe(BlockingMachine machine) => !machine.IsConnected
        ? Text.BlockStateLost
        : machine.State switch
        {
            BlockingState.Working => Text.BlockStateWorking,
            BlockingState.NoFirewall => Text.BlockStateNoFirewall,
            BlockingState.Failed => Text.BlockStateFailed,
            _ => Text.BlockStateTurnedOff,
        };

    private static string ToJson(ListBlocksReply reply) => Json.Write(new
    {
        SchemaVersion,
        Machines = reply.Machines.Select(machine => new { machine.Name, machine.IsConnected, State = Json.Name(machine.State) }),
        Blocks = reply.Blocks.Select(block => new
        {
            block.Address,
            block.CreatedBy,
            ExpiresAt = block.ExpiresAt.ToDateTimeOffset(),
            Machines = block.Machines.ToArray(),
        }),
    });
}
