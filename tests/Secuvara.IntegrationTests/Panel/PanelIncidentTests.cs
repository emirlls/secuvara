using System.Net;
using System.Text.Json;
using Secuvara.Application.Access;
using Secuvara.Application.Detection;

namespace Secuvara.IntegrationTests.Panel;

public sealed class PanelIncidentTests : PanelTestBase
{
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

    private static Task ActAsync(PanelClient client, object activity) =>
        client.ExpectAsync(HttpStatusCode.NoContent, HttpMethod.Post, "/api/incidents/1/activities", activity);
}
