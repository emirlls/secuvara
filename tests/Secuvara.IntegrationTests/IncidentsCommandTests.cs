using System.Globalization;
using System.Text.Json;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Cli;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

public sealed class IncidentsCommandTests : IAsyncLifetime
{
    private readonly TestEndpoint _test = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private RunningServer _server = null!;

    public IncidentsCommandTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _server = await RunningServer.StartAsync(_test);

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        _output.Dispose();
        _error.Dispose();
        _test.Dispose();
    }

    [Fact]
    public async Task Says_so_when_there_are_no_incidents()
    {
        Assert.Equal(ExitCode.Success, await RunAsync("incidents", "list"));
        Assert.Contains("No incidents", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_incidents()
    {
        await AttackAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("incidents", "list"));
        Assert.Contains("203.0.113.7", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Critical", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Successful login after many failures", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shows_reason_advice_and_evidence()
    {
        await AttackAsync();

        Assert.Equal(ExitCode.Success, await RunAsync("incidents", "show", "1"));
        Assert.Contains("AUTH-001", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("AUTH-003", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Ask the owner of the account", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Trying to get in", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Accepted password", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Explains_incidents_in_turkish()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("tr-TR");
        await AttackAsync();

        await RunAsync("incidents", "show", "1");

        Assert.Contains("başarılı giriş", _output.ToString(), StringComparison.Ordinal);
        Assert.Contains("Kritik", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_incidents_as_json()
    {
        await AttackAsync();

        await RunAsync("incidents", "list", "--json");

        var json = JsonDocument.Parse(_output.ToString()).RootElement;
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        var incident = Assert.Single(json.GetProperty("incidents").EnumerateArray());
        Assert.Equal(1, incident.GetProperty("id").GetInt64());
        Assert.Equal("critical", incident.GetProperty("severity").GetString());
        Assert.Equal("likelySucceeded", incident.GetProperty("outcome").GetString());
        Assert.Equal("203.0.113.7", incident.GetProperty("sourceIp").GetString());
    }

    [Fact]
    public async Task Shows_an_incident_as_json()
    {
        await AttackAsync();

        await RunAsync("incidents", "show", "1", "--json");

        var json = JsonDocument.Parse(_output.ToString()).RootElement;
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(1, json.GetProperty("incident").GetProperty("id").GetInt64());
        var alerts = json.GetProperty("alerts").EnumerateArray().ToList();
        Assert.Equal(["AUTH-001", "AUTH-003"], alerts.Select(a => a.GetProperty("ruleId").GetString()));
        Assert.Equal(11, alerts[1].GetProperty("evidence").GetArrayLength());
    }

    [Fact]
    public async Task An_unknown_incident_has_its_own_exit_code()
    {
        Assert.Equal(ExitCode.NotFound, await RunAsync("incidents", "show", "99"));
        Assert.Empty(_output.ToString());
        Assert.Contains("99", _error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("incidents", "show", "abc")]
    [InlineData("incidents", "list", "--limit", "0")]
    [InlineData("incidents")]
    public async Task Wrong_usage_is_refused(params string[] args) =>
        Assert.Equal(ExitCode.InvalidUsage, await RunAsync(args));

    private Task<int> RunAsync(params string[] args) =>
        CommandLine.RunAsync(args, _test.Endpoint, _output, _error, Token);

    private async Task AttackAsync()
    {
        using var channel = IpcChannel.Create(_test.Endpoint);
        var request = new SendEventsRequest { Source = "journal/sshd", Host = "server-1", Position = "p" };
        request.Events.AddRange(Enumerable.Range(0, 10).Select(i => Event(i, "auth.failure", "Failed password")));
        request.Events.Add(Event(10, "auth.success", "Accepted password"));
        await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(request, cancellationToken: Token);
    }

    private static Event Event(int second, string type, string excerpt) => new()
    {
        Type = type,
        OccurredAt = new DateTime(2026, 1, 1, 12, 0, second, DateTimeKind.Utc).ToTimestamp(),
        SourceRef = $"{second}",
        SourceIp = "203.0.113.7",
        User = "root",
        Excerpt = excerpt,
    };
}
