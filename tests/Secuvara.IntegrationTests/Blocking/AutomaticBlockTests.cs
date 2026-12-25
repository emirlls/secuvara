using System.Net;
using System.Text.Json;
using Google.Protobuf.WellKnownTypes;
using Secuvara.Application.Access;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.IntegrationTests.Panel;

namespace Secuvara.IntegrationTests.Blocking;

/// <summary>From attacks in a log to blocks that nobody asked for one by one.</summary>
public sealed class AutomaticBlockTests : PanelTestBase
{
    private const string Blocks = "/api/blocks";
    private const string Attacker = "203.0.113.7";

    /// <summary>Attacks after those that are expected to be spared, to know when the server is done.</summary>
    private const string Last = "203.0.113.99";

    private int _reference;

    [Fact]
    public async Task Nothing_is_blocked_until_somebody_turns_it_on()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);

        await GuessAsync(Attacker);
        await TurnOnAsync(administrator);
        await GuessAsync(Last);

        Assert.Equal([Last], await WaitForLastAsync(administrator));
        Assert.True((await administrator.GetAsync(Blocks)).GetProperty("isAutomatic").GetBoolean());
    }

    [Fact]
    public async Task Whoever_guesses_passwords_is_blocked_for_the_chosen_time()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await TurnOnAsync(administrator, hours: 3);

        await GuessAsync(Last);
        await WaitForLastAsync(administrator);

        var block = (await administrator.GetAsync(Blocks)).GetProperty("blocks")[0];
        Assert.Equal("rule:AUTH-001", block.GetProperty("createdBy").GetString());
        Assert.Equal(1, block.GetProperty("incidentId").GetInt64());
        Assert.InRange(
            block.GetProperty("expiresAt").GetDateTimeOffset() - block.GetProperty("createdAt").GetDateTimeOffset(),
            TimeSpan.FromHours(2.99),
            TimeSpan.FromHours(3.01));
        Assert.Contains("rule:AUTH-001", (await administrator.GetAsync("/api/audit")).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_removed_block_does_not_come_back_for_the_same_attack()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await TurnOnAsync(administrator);
        await GuessAsync(Attacker);
        await GuessAsync(Last);
        Assert.Equal([Attacker, Last], await WaitForLastAsync(administrator));

        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Blocks}/{Attacker}");
        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Blocks}/{Last}");
        await ReportAsync("auth.failure", Attacker, 5);
        await GuessAsync("203.0.113.98");

        Assert.Equal(["203.0.113.98"], await WaitForAsync(administrator, "203.0.113.98"));
    }

    [Fact]
    public async Task Whoever_signed_in_before_is_spared_but_not_after_a_guessed_password()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await TurnOnAsync(administrator);

        const string Office = "203.0.113.20";
        await ReportAsync("auth.success", Office, 1, minutesAgo: 30);
        await GuessAsync(Office);

        // The first alert is about the attempts. The login after them is the attacker.
        await GuessAsync(Attacker);
        await WaitForAsync(administrator, Attacker);
        await administrator.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Delete, $"{Blocks}/{Attacker}");
        await ReportAsync("auth.success", Attacker, 1);
        await GuessAsync(Last);

        Assert.Equal([Attacker, Last], await WaitForLastAsync(administrator));
    }

    [Fact]
    public async Task Internal_and_excepted_addresses_and_old_attacks_are_spared()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await administrator.ChangeSettingsAsync(new() { ["web.trustedProxies"] = "203.0.113.30" });
        await TurnOnAsync(administrator);

        await GuessAsync("10.0.0.5");
        await GuessAsync("203.0.113.30");
        await GuessAsync("203.0.113.31", minutesAgo: 120);
        await GuessAsync(Last);

        Assert.Equal([Last], await WaitForLastAsync(administrator));
    }

    // A port scan can carry any address as its source.
    [Fact]
    public async Task Port_scans_and_attacks_on_websites_are_left_to_people()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await TurnOnAsync(administrator);

        await ReportAsync("net.blocked", Attacker, 60, target: i => $"{1000 + i}/tcp");
        Assert.Equal(1, (await administrator.GetAsync("/api/incidents")).GetProperty("total").GetInt32());
        await GuessAsync(Last);

        Assert.Equal([Last], await WaitForLastAsync(administrator));
    }

    [Fact]
    public async Task A_block_of_a_person_keeps_its_end()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        await TurnOnAsync(administrator);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Post, Blocks, new { address = Attacker, hours = 720, incidentId = (long?)null });

        await GuessAsync(Attacker);
        await GuessAsync(Last);
        await WaitForLastAsync(administrator);

        var block = (await administrator.GetAsync(Blocks)).GetProperty("blocks").EnumerateArray()
            .Single(b => b.GetProperty("address").GetString() == Attacker);
        Assert.False(Actor.IsRule(block.GetProperty("createdBy").GetString()!));
    }

    private static Task TurnOnAsync(PanelClient administrator, int hours = 24) =>
        administrator.ChangeSettingsAsync(new() { ["blocking.automatic"] = "on", ["blocking.hours"] = $"{hours}" });

    private static Task<string[]> WaitForLastAsync(PanelClient client) => WaitForAsync(client, Last);

    private static async Task<string[]> WaitForAsync(PanelClient client, string address)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        while (true)
        {
            string[] blocked =
            [
                .. (await client.GetAsync(Blocks)).GetProperty("blocks").EnumerateArray()
                    .Select(block => block.GetProperty("address").GetString()!).Order(StringComparer.Ordinal),
            ];

            if (blocked.Contains(address))
            {
                return blocked;
            }

            await Task.Delay(50, timeout.Token);
        }
    }

    private Task GuessAsync(string ip, int minutesAgo = 1) => ReportAsync("auth.failure", ip, 10, minutesAgo);

    private async Task ReportAsync(string type, string ip, int count, int minutesAgo = 1, Func<int, string>? target = null)
    {
        using var channel = IpcChannel.Create(Endpoint.Endpoint);
        var at = DateTime.UtcNow.AddMinutes(-minutesAgo);
        var request = new SendEventsRequest { Source = "journal/sshd", Host = "server-1", Position = $"{_reference}" };
        request.Events.AddRange(Enumerable.Range(0, count).Select(i =>
        {
            var message = new Event
            {
                Type = type,
                OccurredAt = at.AddMilliseconds(i).ToTimestamp(),
                SourceRef = $"{_reference++}",
                SourceIp = ip,
                User = "root",
                Excerpt = "text",
            };

            if (target is not null)
            {
                message.Target = target(i);
            }

            return message;
        }));
        await new SensorGateway.SensorGatewayClient(channel).SendEventsAsync(request, cancellationToken: Token);
    }
}
