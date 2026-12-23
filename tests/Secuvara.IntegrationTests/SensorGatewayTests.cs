using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;
using Secuvara.Application.Incidents;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;

namespace Secuvara.IntegrationTests;

public sealed class SensorGatewayTests : IAsyncLifetime
{
    private const string Source = "journal/sshd";

    private readonly TestEndpoint _test = new();
    private RunningServer _server = null!;
    private GrpcChannel _channel = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private SensorGateway.SensorGatewayClient Client => new(_channel);

    public async ValueTask InitializeAsync()
    {
        _server = await RunningServer.StartAsync(_test);
        _channel = IpcChannel.Create(_test.Endpoint);
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        await _server.DisposeAsync();
        _test.Dispose();
    }

    [Fact]
    public async Task The_position_is_unknown_until_events_were_sent()
    {
        Assert.False((await GetPositionAsync()).HasPosition);

        await SendAsync(Request("p1"));

        Assert.Equal("p1", (await GetPositionAsync()).Position);
    }

    [Fact]
    public async Task Rejects_events_that_only_the_server_may_create() =>
        await AssertRejectedAsync(Request("p1", Failure(1, e => e.Type = "visibility.lost")));

    [Theory]
    [InlineData("web.injection")]
    [InlineData("arp.gateway-changed")]
    [InlineData("http.request")]
    public async Task Rejects_conclusions_and_incomplete_requests(string type) =>
        await AssertRejectedAsync(Request("p1", Failure(1, e => e.Type = type)));

    [Fact]
    public async Task Rejects_events_without_a_time() =>
        await AssertRejectedAsync(Request("p1", Failure(1, e => e.OccurredAt = null)));

    [Fact]
    public async Task Rejects_events_without_a_reference() =>
        await AssertRejectedAsync(Request("p1", Failure(1, e => e.SourceRef = "")));

    [Fact]
    public async Task Rejects_too_many_events_at_once() =>
        await AssertRejectedAsync(Request("p1", [.. Enumerable.Range(0, 1001).Select(i => Failure(i))]));

    [Theory]
    [InlineData("secuvara")]
    [InlineData("")]
    [InlineData("journal/\u001b[31m")]
    public async Task Rejects_an_invalid_source(string source)
    {
        var request = Request("p1");
        request.Source = source;

        await AssertRejectedAsync(request);
    }

    // Account names come from whoever tries to log in. Printed as they are, control characters
    // could rewrite the terminal of the person reading the incident.
    [Fact]
    public async Task Removes_dangerous_characters_from_text_that_attackers_choose()
    {
        await SendAsync(Request("p1", [.. Enumerable.Range(0, 10).Select(i => Failure(i, e =>
        {
            e.User = "a\u001b[2Jb\u202e";
            e.Excerpt = "line\nbreak";
        }))]));

        var evidence = (await _server.GetService<IIncidentReader>().FindAsync(1, Token))!.Evidence[0];

        Assert.Equal("a\ufffd[2Jb\ufffd", evidence.User);
        Assert.Equal("line\ufffdbreak", evidence.Excerpt);
    }

    [Theory]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]
    [InlineData("2001:DB8:0::7", "2001:db8::7")]
    [InlineData("host.example.com", null)]
    public async Task Addresses_are_stored_in_one_form(string sent, string? stored)
    {
        await SendAsync(Request("p1", [.. Enumerable.Range(0, 10).Select(i => Failure(i, e => e.SourceIp = sent))]));

        Assert.Equal(stored, (await _server.GetService<IIncidentReader>().FindAsync(1, Token))!.Incident.SourceIp);
    }

    private static Event Failure(int second, Action<Event>? change = null)
    {
        var message = new Event
        {
            Type = "auth.failure",
            OccurredAt = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddSeconds(second * 0.1).ToTimestamp(),
            SourceRef = $"ref-{second}",
            SourceIp = "203.0.113.7",
            User = "root",
        };
        change?.Invoke(message);
        return message;
    }

    private static SendEventsRequest Request(string position, params Event[] events) =>
        new() { Source = Source, Host = "server-1", Position = position, Events = { events } };

    private async Task<GetPositionReply> GetPositionAsync() =>
        await Client.GetPositionAsync(new GetPositionRequest { Source = Source }, cancellationToken: Token);

    private async Task SendAsync(SendEventsRequest request) =>
        await Client.SendEventsAsync(request, cancellationToken: Token);

    private async Task AssertRejectedAsync(SendEventsRequest request)
    {
        var exception = await Assert.ThrowsAsync<RpcException>(() => SendAsync(request));

        Assert.Equal(StatusCode.InvalidArgument, exception.StatusCode);
        Assert.False((await GetPositionAsync()).HasPosition);
    }
}
