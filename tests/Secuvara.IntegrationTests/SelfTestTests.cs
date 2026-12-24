using System.Globalization;
using System.Text.Json;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Cli;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.IntegrationTests.Panel;

namespace Secuvara.IntegrationTests;

public sealed class SelfTestTests : PanelTestBase
{
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    public SelfTestTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    [Fact]
    public async Task Traces_are_noticed_but_never_become_incidents_or_statistics()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        Assert.Equal(ExitCode.Success, await RunAsync(LeaveBothAsync, "selftest"));
        Assert.Contains("Seen in journal/sshd", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Noticed in web/nginx by WEB-003", _output.ToString(), StringComparison.Ordinal);

        Assert.Equal(0, (await client.GetAsync("/api/incidents")).GetProperty("total").GetInt32());
        var overview = await client.GetAsync("/api/overview");
        Assert.Equal(0, overview.GetProperty("failedLogins").EnumerateArray().Sum(hour => hour.GetProperty("count").GetInt32()));
        var checks = (await client.GetAsync("/api/self-test")).GetProperty("test").GetProperty("checks").EnumerateArray();
        Assert.All(checks, check => Assert.Equal("noticed", check.GetProperty("outcome").GetString()));
        Assert.Contains(
            (await client.GetAsync("/api/audit")).GetRawText().Split('"'), text => text == "selfTest.started");
    }

    [Fact]
    public async Task A_missed_trace_has_its_own_exit_code()
    {
        Assert.Equal(ExitCode.SelfTestFailed, await RunAsync(
            (_, _) => Task.FromResult(Traces(TraceState.NothingToTest, TraceState.Left)),
            "selftest", "--json", "--wait", "1"));

        var checks = JsonDocument.Parse(_output.ToString()).RootElement.GetProperty("checks").EnumerateArray().ToList();
        Assert.Equal(["nothingToTest", "missed"], checks.Select(check => check.GetProperty("outcome").GetString()));
    }

    [Fact]
    public async Task A_rule_that_is_off_does_not_fire()
    {
        Assert.Equal(ExitCode.Success, await RunAsync(LeaveBothAsync, "rules", "disable", "WEB-003"));
        Assert.Equal(ExitCode.Success, await RunAsync(LeaveBothAsync, "selftest"));

        Assert.Contains("Seen in web/nginx, but no rule fired", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Real_attacks_during_a_test_are_reported()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        await RunAsync(
            async (mark, token) =>
            {
                // Somebody else has read the mark, for example in a log.
                await SendAsync("web/nginx", Request(mark, "203.0.113.7"));
                return await LeaveBothAsync(mark, token);
            },
            "selftest");

        Assert.Equal(1, (await client.GetAsync("/api/incidents")).GetProperty("total").GetInt32());
    }

    private async Task<IReadOnlyList<SelfTestTrace>> LeaveBothAsync(string mark, CancellationToken cancellationToken)
    {
        await SendAsync("journal/sshd", new Event
        {
            Type = "auth.failure",
            OccurredAt = DateTime.UtcNow.ToTimestamp(),
            SourceRef = "login",
            SourceIp = "127.0.0.1",
            User = mark,
        });
        await SendAsync("web/nginx", Request(mark, "127.0.0.1"));
        return Traces(TraceState.Left, TraceState.Left);
    }

    private static Event Request(string mark, string ip) => new()
    {
        Type = "http.request",
        OccurredAt = DateTime.UtcNow.ToTimestamp(),
        SourceRef = $"request-{ip}",
        SourceIp = ip,
        Web = new Secuvara.Contracts.Ipc.V1.WebRequest
        {
            Method = "GET",
            Target = $"/{mark}?id=1%27%20UNION%20SELECT%20NULL--",
            Status = 404,
        },
    };

    private static IReadOnlyList<SelfTestTrace> Traces(TraceState login, TraceState website) =>
    [
        new SelfTestTrace { Kind = SelfTestKind.Login, State = login },
        new SelfTestTrace { Kind = SelfTestKind.Website, State = website },
    ];

    private async Task SendAsync(string source, Event trace)
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        var request = new SendEventsRequest { Source = source, Host = "server-1", Position = trace.SourceRef };
        request.Events.Add(trace);
        await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(request, cancellationToken: Token);
    }

    private Task<int> RunAsync(
        Func<string, CancellationToken, Task<IReadOnlyList<SelfTestTrace>>> leaveTraces, params string[] args) =>
        CommandLine.RunAsync(
            args, Endpoint.Endpoint, _output, _error, Token, LocalMachine.Current with { LeaveTraces = leaveTraces });
}
