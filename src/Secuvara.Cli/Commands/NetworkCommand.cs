using System.CommandLine;
using System.Net;
using Grpc.Core;
using Secuvara.Cli.Resources;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.Cli.Commands;

internal static class NetworkCommand
{
    private const int SchemaVersion = 1;

    public static Command Create(IpcEndpoint endpoint) => new("network", Text.NetworkDescription)
    {
        CreateShow(endpoint),
        CreateChange(
            endpoint,
            "approve",
            Text.NetworkApproveDescription,
            (client, request, options) => client.ApproveGatewayAsync(request, options),
            Text.GatewayNotFound),
        CreateChange(
            endpoint,
            "revoke",
            Text.NetworkRevokeDescription,
            (client, request, options) => client.RevokeGatewayAsync(request, options),
            Text.ApprovalNotFound),
    };

    private static Command CreateShow(IpcEndpoint endpoint)
    {
        var json = new Option<bool>("--json") { Description = Text.JsonOptionDescription };
        var command = new Command("show", Text.NetworkShowDescription) { json };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => client.GetNetworkAsync(new GetNetworkRequest(), options),
            result.GetValue(json) ? ToJson : Describe,
            cancellationToken));

        return command;
    }

    private static Command CreateChange(
        IpcEndpoint endpoint,
        string name,
        string description,
        Func<Management.ManagementClient, GatewayApprovalRequest, CallOptions, AsyncUnaryCall<GatewayApprovalReply>> call,
        Func<string, string> notFound)
    {
        var address = new Argument<string>("address") { Description = Text.GatewayAddressDescription };
        var mac = new Argument<string>("mac") { Description = Text.GatewayMacDescription };
        var command = new Command(name, description) { address, mac };

        command.SetAction((result, cancellationToken) => ServerCall.RunAsync(
            endpoint,
            result,
            (client, options) => call(
                client,
                new GatewayApprovalRequest
                {
                    SystemUser = Caller.SystemUser,
                    Address = result.GetRequiredValue(address),
                    Mac = result.GetRequiredValue(mac),
                },
                options),
            reply => reply.Result == ChangeResult.Saved
                ? Text.Saved
                : throw new RefusedException(ExitCode.InvalidValue, Text.InvalidMac(result.GetRequiredValue(mac))),
            cancellationToken,
            notFound: notFound(result.GetRequiredValue(address))));

        return command;
    }

    private static string Describe(GetNetworkReply reply)
    {
        if (reply.Devices.Count == 0 && reply.Approvals.Count == 0)
        {
            return Text.NetworkEmpty;
        }

        var devices = Layout.Table([
            [Text.Address, Text.Mac, Text.Gateway, Text.Interface, Text.LastSeenTitle],
            .. Sort(reply.Devices).Select(device => new[]
            {
                device.Address,
                device.Mac,
                device.HasGateway ? Describe(device.Gateway) : string.Empty,
                device.Interface,
                LocalTime.Format(device.LastSeenAt),
            }),
        ]);

        return reply.Approvals.Count == 0 ? devices : string.Join(Environment.NewLine, [
            devices,
            string.Empty,
            Layout.Table([
                [Text.ApprovedGateway, Text.Mac, Text.ApprovedBy],
                .. reply.Approvals.Select(approval => new[] { approval.Address, approval.Mac, approval.ApprovedBy }),
            ]),
        ]);
    }

    private static string Describe(GatewayState state) => state switch
    {
        GatewayState.AwaitingApproval => Text.GatewayAwaitingApproval,
        GatewayState.Approved => Text.GatewayApproved,
        GatewayState.Unexpected => Text.GatewayUnexpected,
        _ => Text.Unknown,
    };

    /// <summary>Gateways first, then in the order of the addresses.</summary>
    private static IEnumerable<NetworkDevice> Sort(IEnumerable<NetworkDevice> devices) => devices
        .OrderByDescending(device => device.HasGateway)
        .ThenBy(device => device.Interface, StringComparer.Ordinal)
        .ThenBy(device => IPAddress.TryParse(device.Address, out var address)
            ? Convert.ToHexString(address.GetAddressBytes())
            : device.Address, StringComparer.Ordinal);

    private static string ToJson(GetNetworkReply reply) => Json.Write(new
    {
        SchemaVersion,
        Devices = Sort(reply.Devices).Select(device => new
        {
            device.Interface,
            device.Address,
            device.Mac,
            Gateway = device.HasGateway ? Json.Name(device.Gateway) : null,
            LastSeenAt = device.LastSeenAt.ToDateTimeOffset(),
        }),
        Approvals = reply.Approvals.Select(approval => new { approval.Address, approval.Mac, approval.ApprovedBy }),
    });
}
