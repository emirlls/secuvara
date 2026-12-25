using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Secuvara.Application.Audit;
using Secuvara.Application.Incidents;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;
using Secuvara.Infrastructure.Storage;
using Secuvara.IntegrationTests.Mail;

namespace Secuvara.IntegrationTests.Webhooks;

public sealed class WebhookTests : MailTestBase
{
    private const string Name = "Security team";

    [Theory]
    [InlineData(WebhookKind.Slack)]
    [InlineData(WebhookKind.Teams)]
    [InlineData(WebhookKind.Discord)]
    [InlineData(WebhookKind.Generic)]
    public async Task Every_kind_hears_about_an_incident_once_and_again_when_it_becomes_critical(WebhookKind kind)
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat, kind);
        await AttackAsync();
        await SendAsync();
        await AttackAsync();
        await SendAsync();

        var first = Assert.Single(chat.Messages).GetRawText();
        Assert.Contains("Many failed logins from one source", first, StringComparison.Ordinal);
        Assert.Contains("https://secuvara.example.com:8470/incidents/1", first, StringComparison.Ordinal);
        Assert.Contains(Attacker, first, StringComparison.Ordinal);

        await BreakInAsync();
        await SendAsync();
        await SendAsync();

        Assert.Equal(2, chat.Messages.Count);
        Assert.Contains("ritical", chat.Messages.Last().GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(WebhookKind.Slack)]
    [InlineData(WebhookKind.Teams)]
    [InlineData(WebhookKind.Discord)]
    [InlineData(WebhookKind.Generic)]
    public async Task Messages_contain_no_log_text_or_account_and_addresses_only_on_request(WebhookKind kind)
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat, kind, detail: DetailLevel.Summary);
        await AttackAsync();
        await SendAsync();

        var message = Assert.Single(chat.Messages).GetRawText();
        Assert.DoesNotContain("secret", message, StringComparison.Ordinal);
        Assert.DoesNotContain(Attacker, message, StringComparison.Ordinal);
        Assert.DoesNotContain("AUTH-001", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Messages_are_written_in_the_language_of_the_webhook()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat, WebhookKind.Slack, language: "tr");
        await AttackAsync();
        await SendAsync();

        Assert.StartsWith(
            "*[Secuvara] Orta: Tek kaynaktan çok sayıda başarısız giriş (server-1)*",
            Assert.Single(chat.Messages).GetProperty("text").GetString(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Less_serious_incidents_than_wanted_are_not_sent()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat, from: Severity.Critical);
        await AttackAsync();
        await SendAsync();
        Assert.Empty(chat.Messages);

        await BreakInAsync();
        await SendAsync();
        Assert.Single(chat.Messages);
    }

    [Fact]
    public async Task A_resolved_incident_that_goes_on_is_sent_again()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);
        await AttackAsync();
        await SendAsync();
        await Get<IncidentHandling>().AddAsync(Admin, 1, new IncidentDecision(IncidentStatus.Resolved), Token);

        await IngestAsync([Event(EventTypes.AuthenticationFailure, Attacker)]);
        await SendAsync();

        Assert.Equal(2, chat.Messages.Count);
    }

    [Fact]
    public async Task A_flood_of_incidents_is_combined_within_the_hourly_limit()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await ConfigureAsync(new() { ["mail.hourlyLimit"] = "3" });
        await AddAsync(chat, WebhookKind.Generic);

        for (var i = 1; i <= 15; i++)
        {
            await AttackAsync($"203.0.113.{i}");
        }

        await SendAsync();

        Assert.Equal(["incident", "incident", "incidents"], chat.Messages.Select(m => m.GetProperty("type").GetString()));
        Assert.Equal(13, chat.Messages.Last().GetProperty("incidents").GetArrayLength());

        await AttackAsync("198.51.100.1");
        await SendAsync();
        Assert.Equal(3, chat.Messages.Count);

        Time.Advance(TimeSpan.FromMinutes(61));
        await SendAsync();
        Assert.Equal(4, chat.Messages.Count);
    }

    [Fact]
    public async Task What_could_not_be_sent_is_tried_again_later_even_after_a_restart()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);
        chat.Status = HttpStatusCode.ServiceUnavailable;
        await AttackAsync();
        await SendAsync();
        await SendAsync();

        Assert.Equal(1, chat.Requests);
        var webhook = await FindAsync();
        Assert.Equal((WebhookFailureCode.Refused, "HTTP 503"), (webhook.Failure!.Value, webhook.FailureDetail));

        chat.Status = HttpStatusCode.OK;
        await RestartAsync();
        Time.Advance(TimeSpan.FromMinutes(1));
        await SendAsync();

        Assert.Single(chat.Messages);
        Assert.Null((await FindAsync()).Failure);
    }

    [Fact]
    public async Task News_that_waited_for_days_is_not_sent_anymore()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);
        chat.Status = HttpStatusCode.NotFound;
        await AttackAsync();
        await SendAsync();

        chat.Status = HttpStatusCode.OK;
        Time.Advance(TimeSpan.FromDays(3));
        await SendAsync();

        Assert.Empty(chat.Messages);
        Assert.Empty(await Get<IWebhookStore>().ListNoticesAsync(Token));
    }

    [Fact]
    public async Task One_broken_webhook_does_not_hold_up_the_others()
    {
        await using var broken = await FakeWebhookServer.StartAsync();
        await using var working = await FakeWebhookServer.StartAsync();
        broken.Status = HttpStatusCode.NotFound;
        await AddAsync(broken, name: "A");
        await AddAsync(working, name: "B");
        await AttackAsync();
        await SendAsync();

        Assert.Equal(1, broken.Requests);
        Assert.Single(working.Messages);
    }

    [Fact]
    public async Task A_message_does_not_follow_a_redirect()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);
        chat.Status = HttpStatusCode.TemporaryRedirect;

        var result = await Get<WebhookAdministration>().SendTestAsync(Name, Token);

        Assert.Equal(new WebhookFailure(WebhookFailureCode.Refused, "HTTP 307"), result!.Failure);
        Assert.Equal(1, chat.Requests);
    }

    [Fact]
    public async Task A_correction_or_a_test_that_works_sends_what_waited()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);
        chat.Status = HttpStatusCode.NotFound;
        await AttackAsync();
        await SendAsync();
        chat.Status = HttpStatusCode.OK;

        // Without another address, so the stored one stays.
        Assert.Null((await Get<WebhookAdministration>().SendTestAsync("SECURITY TEAM", Token))!.Failure);
        await SendAsync();
        Assert.Equal(2, chat.Messages.Count);

        chat.Status = HttpStatusCode.NotFound;
        await AttackAsync("198.51.100.1");
        await SendAsync();
        chat.Status = HttpStatusCode.OK;
        Assert.Equal(WebhookError.None, await SaveAsync(Name, chat.Address));
        await SendAsync();
        Assert.Equal(3, chat.Messages.Count);
    }

    [Fact]
    public async Task Removed_webhooks_hear_nothing_more_and_leave_no_address()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);
        await AttackAsync();

        Assert.True(await Get<WebhookAdministration>().RemoveAsync(Admin, Name, Token));
        await SendAsync();

        Assert.Equal(0, chat.Requests);
        Assert.Null(await Get<IWebhookStore>().FindAddressAsync(Name, Token));
        Assert.False(await Get<WebhookAdministration>().RemoveAsync(Admin, Name, Token));
        Assert.Null(await Get<WebhookAdministration>().SendTestAsync(Name, Token));
    }

    [Fact]
    public async Task The_address_is_neither_stored_readable_nor_written_to_the_audit_log()
    {
        await using var chat = await FakeWebhookServer.StartAsync();
        await AddAsync(chat);

        await using var context = await Get<IDbContextFactory<SecuvaraDbContext>>().CreateDbContextAsync(Token);
        Assert.DoesNotContain(
            await context.Secrets.Select(s => s.Value).ToListAsync(Token),
            value => value.Contains(FakeWebhookServer.Secret, StringComparison.Ordinal));
        var entry = await context.AuditEntries.SingleAsync(e => e.Action == AuditActions.WebhookSaved, Token);
        Assert.Contains("127.0.0.1", entry.After, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeWebhookServer.Secret, entry.After, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://chat.example.com/x")]
    [InlineData("https://user:password@chat.example.com/x")]
    [InlineData("ftp://chat.example.com/x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("chat.example.com")]
    [InlineData("")]
    public async Task Unsafe_addresses_are_refused(string address) =>
        Assert.Equal(WebhookError.InvalidAddress, await SaveAsync(Name, address));

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\nb")]
    public async Task Names_that_do_not_fit_into_an_address_are_refused(string name) =>
        Assert.Equal(WebhookError.InvalidName, await SaveAsync(name, "https://chat.example.com/x"));

    [Fact]
    public async Task Hostile_names_of_machines_become_neither_links_nor_mentions()
    {
        await using var slack = await FakeWebhookServer.StartAsync();
        await using var discord = await FakeWebhookServer.StartAsync();
        await AddAsync(slack, WebhookKind.Slack, name: "slack");
        await AddAsync(discord, WebhookKind.Discord, name: "discord");
        var hostile = Event(EventTypes.AuthenticationFailure, Attacker) with { Host = "<!channel> [x](https://evil.example)" };
        await IngestAsync([.. Enumerable.Range(0, 10).Select(i => hostile with { Id = Guid.CreateVersion7(), SourceRef = $"h{i}" })]);
        await SendAsync();

        Assert.DoesNotContain("<!channel>", Assert.Single(slack.Messages).GetProperty("text").GetString(), StringComparison.Ordinal);
        var message = Assert.Single(discord.Messages);
        Assert.Equal(0, message.GetProperty("allowed_mentions").GetProperty("parse").GetArrayLength());
        Assert.DoesNotContain("[x](", message.GetProperty("embeds")[0].GetProperty("title").GetString(), StringComparison.Ordinal);
    }

    private Task SendAsync() => Get<WebhookDelivery>().SendDueAsync(Token);

    private async Task<Webhook> FindAsync() => Assert.Single(await Get<WebhookAdministration>().ListAsync(Token));

    private async Task AddAsync(
        FakeWebhookServer chat,
        WebhookKind kind = WebhookKind.Slack,
        string name = Name,
        string language = "en",
        Severity from = Severity.Medium,
        DetailLevel detail = DetailLevel.Technical) =>
        Assert.Equal(
            WebhookError.None,
            await Get<WebhookAdministration>().SaveAsync(
                Admin, new WebhookValues(name, kind, chat.Address, language, from, detail), Token));

    private Task<WebhookError> SaveAsync(string name, string address) => Get<WebhookAdministration>().SaveAsync(
        Admin, new WebhookValues(name, WebhookKind.Slack, address, "en", Severity.Medium, DetailLevel.Technical), Token);
}
