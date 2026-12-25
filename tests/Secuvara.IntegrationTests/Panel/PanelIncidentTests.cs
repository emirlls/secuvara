using System.Net;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Detection;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelIncidentTests : PanelTestBase
{
    private static readonly string[] s_testers = ["203.0.113.7"];

    [Fact]
    public async Task Incidents_are_explained_in_the_requested_language()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);

        var english = await client.GetAsync("/api/incidents/1?language=en");
        var turkish = await client.GetAsync("/api/incidents/1?language=tr");

        Assert.Equal("Many failed logins from one source", Title(english));
        Assert.Equal("Tek kaynaktan çok sayıda başarısız giriş", Title(turkish));
    }

    [Fact]
    public async Task Evidence_is_only_shown_to_roles_that_may_see_it()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        await ReportFailuresAsync(0, 10, excerpt: "private-text");

        Assert.Contains(
            "private-text", (await administrator.GetAsync("/api/incidents/1")).GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(
            "private-text", (await viewer.GetAsync("/api/incidents/1")).GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Decisions_and_notes_are_recorded_with_their_author()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);

        await ActAsync(client, new { status = "investigating", note = "Asked the hoster." });
        await ActAsync(client, new { status = "falsePositive" });

        var details = await client.GetAsync("/api/incidents/1");
        Assert.Equal("falsePositive", Status(details));
        Assert.Equal(
            [("admin", "Asked the hoster."), ("admin", null)],
            details.GetProperty("activities").EnumerateArray()
                .Select(a => (a.GetProperty("author").GetString(), a.GetProperty("note").GetString())));
        Assert.Equal(0, (await client.GetAsync("/api/incidents")).GetProperty("total").GetInt32());
        Assert.Equal(1, (await client.GetAsync("/api/incidents?open=false")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Empty_and_oversized_notes_are_refused()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);

        foreach (var note in new[] { " ", new string('x', 4001) })
        {
            await client.ExpectAsync(
                HttpStatusCode.BadRequest, HttpMethod.Post, "/api/incidents/1/activities", new { note });
        }
    }

    [Fact]
    public async Task An_attack_that_continues_reopens_a_resolved_incident()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        await ActAsync(client, new { status = "resolved" });

        await ReportFailuresAsync(10, 1);

        Assert.Equal("new", Status(await client.GetAsync("/api/incidents/1")));
    }

    [Fact]
    public async Task An_attack_that_continues_leaves_other_decisions_alone()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        await ActAsync(client, new { status = "falsePositive" });

        await ReportFailuresAsync(10, 1);

        Assert.Equal("falsePositive", Status(await client.GetAsync("/api/incidents/1")));
    }

    [Fact]
    public async Task An_incident_is_assigned_to_somebody_and_released_again()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var analyst = await administrator.CreateUserAsync(Server, "alice", UserRole.Analyst);
        await ReportFailuresAsync(0, 10);
        Assert.Null(Assignee(await analyst.GetAsync("/api/incidents/1")));

        await ActAsync(administrator, new { assignee = "ALICE", note = "Please have a look." });

        Assert.Equal("alice", Assignee(await analyst.GetAsync("/api/incidents/1")));
        Assert.Equal(1, await CountMineAsync(analyst));
        Assert.Equal(0, await CountMineAsync(administrator));

        await ActAsync(analyst, new { assignee = "" });

        var details = await analyst.GetAsync("/api/incidents/1");
        Assert.Null(Assignee(details));
        Assert.Equal("new", Status(details));
        Assert.Equal(
            [("admin", "alice"), ("alice", "")],
            details.GetProperty("activities").EnumerateArray()
                .Select(a => (a.GetProperty("author").GetString(), a.GetProperty("assignee").GetString())));
    }

    [Fact]
    public async Task Incidents_are_only_assigned_to_people_who_can_handle_them()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        using var former = await administrator.CreateUserAsync(Server, "former", UserRole.Analyst);
        using var alice = await administrator.CreateUserAsync(Server, "alice", UserRole.Analyst);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Put,
            $"/api/users/{await administrator.FindUserIdAsync("former")}/enabled",
            new { isEnabled = false });
        await ReportFailuresAsync(0, 10);

        foreach (var assignee in new[] { "viewer", "former", "nobody" })
        {
            await administrator.ExpectAsync(
                HttpStatusCode.BadRequest, HttpMethod.Post, "/api/incidents/1/activities", new { assignee });
        }

        Assert.Equal(
            ["admin", "alice"],
            (await alice.GetAsync("/api/incidents/assignees")).EnumerateArray().Select(name => name.GetString()));
        await viewer.ExpectAsync(HttpStatusCode.Forbidden, HttpMethod.Get, "/api/incidents/assignees");
    }

    [Theory]
    [InlineData("investigating")]
    [InlineData("resolved")]
    public async Task An_attack_that_continues_stays_with_whoever_handles_it(string status)
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        await ActAsync(client, new { status, assignee = "admin" });

        await ReportFailuresAsync(10, 1);

        Assert.Equal("admin", Assignee(await client.GetAsync("/api/incidents/1")));
    }

    [Fact]
    public async Task Incidents_can_be_filtered_and_paged()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        for (var i = 1; i <= 27; i++)
        {
            await ReportFailuresAsync(i * 20, 10, $"203.0.113.{i}");
        }

        var second = await client.GetAsync("/api/incidents?page=2");
        Assert.Equal(27, second.GetProperty("total").GetInt32());
        Assert.Equal(2, second.GetProperty("incidents").GetArrayLength());
        Assert.Equal(1, (await client.GetAsync("/api/incidents?source=113.27")).GetProperty("total").GetInt32());
        Assert.Equal(0, (await client.GetAsync("/api/incidents?minimumSeverity=high")).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_attack_map_shows_what_is_looked_for_and_what_was_seen()
    {
        using var administrator = await PanelClient.SetUpAdministratorAsync(Server);
        using var viewer = await administrator.CreateUserAsync(Server, "viewer", UserRole.Viewer);
        await ReportFailuresAsync(0, 10);
        await administrator.ExpectAsync(
            HttpStatusCode.NoContent, HttpMethod.Put, "/api/rules/AUTH-002", new { isEnabled = false });

        var tactics = (await viewer.GetAsync("/api/attack-map")).GetProperty("tactics").EnumerateArray()
            .ToDictionary(t => t.GetProperty("tactic").GetString()!, t => t.GetProperty("techniques").EnumerateArray().ToList());
        var techniques = tactics["credentialAccess"].ToDictionary(t => t.GetProperty("id").GetString()!);

        Assert.Equal(15, tactics.Count);
        Assert.Empty(tactics["exfiltration"]);
        Assert.Equal(1, techniques["T1110.001"].GetProperty("incidents").GetInt32());
        Assert.Equal(0, techniques["T1110.003"].GetProperty("incidents").GetInt32());
        Assert.False(techniques["T1110.003"].GetProperty("rules")[0].GetProperty("isEnabled").GetBoolean());
        await viewer.ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Get, "/api/attack-map?days=91");
    }

    [Fact]
    public async Task False_alarms_are_not_on_the_attack_map()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);

        Assert.True(await CountOnMapAsync() > 0);
        await ActAsync(client, new { status = "falsePositive" });
        Assert.Equal(0, await CountOnMapAsync());

        async Task<int> CountOnMapAsync() => (await client.GetAsync("/api/attack-map")).GetProperty("tactics").EnumerateArray()
            .SelectMany(tactic => tactic.GetProperty("techniques").EnumerateArray())
            .Sum(technique => technique.GetProperty("incidents").GetInt32());
    }

    [Theory]
    [InlineData("T1110.001", 1)]
    [InlineData("T1190", 0)]
    [InlineData("nonsense", 0)]
    public async Task Incidents_can_be_filtered_by_technique(string technique, int expected)
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);

        var found = await client.GetAsync($"/api/incidents?technique={technique}");

        Assert.Equal(expected, found.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_live_page_lists_what_was_noticed_last_first()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(100, 10, "203.0.113.1", excerpt: "private-text");

        // Happened earlier, but was noticed later.
        await ReportFailuresAsync(0, 10, "203.0.113.2");

        var alerts = await client.GetAsync("/api/alerts?language=tr");

        Assert.Equal(["203.0.113.2", "203.0.113.1"], Sources(alerts));
        var first = alerts[0];
        Assert.Equal("Tek kaynaktan çok sayıda başarısız giriş", first.GetProperty("title").GetString());
        Assert.Equal(2, first.GetProperty("incidentId").GetInt64());
        Assert.Equal(JsonValueKind.Null, first.GetProperty("pentest").ValueKind);
        Assert.DoesNotContain("private-text", alerts.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("search=113.2", 1)]
    [InlineData("search=SERVER-1", 2)]
    [InlineData("search=%25", 0)]
    [InlineData("search=server_1", 0)]
    [InlineData("minimumSeverity=medium", 2)]
    [InlineData("minimumSeverity=high", 0)]
    public async Task The_live_page_can_be_filtered(string filter, int expected)
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10, "203.0.113.1");
        await ReportFailuresAsync(0, 10, "203.0.113.2");

        Assert.Equal(expected, (await client.GetAsync($"/api/alerts?{filter}")).GetArrayLength());
    }

    [Fact]
    public async Task The_live_page_labels_authorized_tests()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        await client.ExpectAsync(HttpStatusCode.OK, HttpMethod.Post, "/api/pentests", new
        {
            name = "Yearly test",
            startsAt = DateTime.UtcNow.Date,
            endsAt = DateTime.UtcNow.Date.AddDays(1),
            sources = s_testers,
        });

        Assert.Equal("Yearly test", (await client.GetAsync("/api/alerts"))[0].GetProperty("pentest").GetString());
    }

    [Fact]
    public async Task The_overview_counts_open_incidents_and_failed_logins()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);

        var overview = await client.GetAsync("/api/overview");

        Assert.Equal(1, overview.GetProperty("open").EnumerateArray()
            .Single(o => o.GetProperty("severity").GetString() == "medium").GetProperty("count").GetInt32());
        var hours = overview.GetProperty("failedLogins").EnumerateArray().ToList();
        Assert.Equal(24, hours.Count);
        Assert.Equal(10, hours.Sum(h => h.GetProperty("count").GetInt32()));
        Assert.Equal("neverConnected", overview.GetProperty("coverage")
            .GetProperty("machines").EnumerateArray().Single().GetProperty("sensor").GetString());
        Assert.Equal(1, overview.GetProperty("stages").GetProperty("accessAttempt").GetInt32());
        Assert.Equal(0, overview.GetProperty("stages").GetProperty("access").GetInt32());
        Assert.Equal(1, overview.GetProperty("started").GetInt32());
    }

    [Fact]
    public async Task Trends_leave_out_false_alarms_but_count_them()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        await ReportFailuresAsync(100, 10, "203.0.113.8");
        await ActAsync(client, new { status = "falsePositive" });

        var trends = await client.GetAsync("/api/trends?days=7&timeZone=Europe/Istanbul&language=tr");

        Assert.Equal(1, trends.GetProperty("incidents").GetInt32());
        Assert.Equal(1, trends.GetProperty("falseAlarms").GetInt32());
        Assert.Equal(0, trends.GetProperty("previousIncidents").GetInt32());
        Assert.Equal(7, trends.GetProperty("days").GetArrayLength());
        Assert.Equal("203.0.113.8", trends.GetProperty("sources")[0].GetProperty("name").GetString());
        Assert.Equal("Tek kaynaktan çok sayıda başarısız giriş", trends.GetProperty("rules")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Trends_are_not_compared_with_days_whose_incidents_were_deleted()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        var version = (await client.GetAsync("/api/settings")).GetProperty("version").GetInt32();
        await client.ExpectAsync(
            HttpStatusCode.NoContent,
            HttpMethod.Put,
            "/api/settings",
            new { version, values = new Dictionary<string, string> { ["retention.incidents"] = "30" } });

        var trends = await client.GetAsync("/api/trends?days=30");

        Assert.Equal(JsonValueKind.Null, trends.GetProperty("previousIncidents").ValueKind);
    }

    [Theory]
    [InlineData("days=0")]
    [InlineData("days=91")]
    [InlineData("days=7&timeZone=Nowhere")]
    public async Task Impossible_trends_are_refused(string query)
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);

        await client.ExpectAsync(HttpStatusCode.BadRequest, HttpMethod.Get, $"/api/trends?{query}");
    }

    [Fact]
    public async Task Old_incidents_are_deleted_with_their_evidence_and_notes()
    {
        using var client = await PanelClient.SetUpAdministratorAsync(Server);
        await ReportFailuresAsync(0, 10);
        await ActAsync(client, new { note = "note" });

        var deleted = await Server.GetService<IRetentionStore>()
            .DeleteIncidentsAsync(DateTimeOffset.UtcNow.AddDays(1), Token);

        Assert.Equal(1, deleted);
        await client.ExpectAsync(HttpStatusCode.NotFound, HttpMethod.Get, "/api/incidents/1");
    }

    private static string? Title(JsonElement details) =>
        details.GetProperty("incident").GetProperty("title").GetString();

    private static string? Status(JsonElement details) =>
        details.GetProperty("incident").GetProperty("status").GetString();

    private static string? Assignee(JsonElement details) =>
        details.GetProperty("incident").GetProperty("assignee").GetString();

    private static async Task<int> CountMineAsync(PanelClient client) =>
        (await client.GetAsync("/api/incidents?mine=true")).GetProperty("total").GetInt32();

    private static IEnumerable<string?> Sources(JsonElement alerts) =>
        alerts.EnumerateArray().Select(alert => alert.GetProperty("sourceIp").GetString());

    private static Task ActAsync(PanelClient client, object activity) =>
        client.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/incidents/1/activities", activity);
}
