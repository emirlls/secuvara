using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Testing;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;

namespace Secuvara.IntegrationTests.Mail;

public sealed class NotificationTests : MailTestBase
{
    [Fact]
    public async Task Everybody_gets_mail_in_their_own_language()
    {
        await AddRecipientAsync("en@example.com", "en");
        await AddRecipientAsync("tr@example.com", "tr");
        await AttackAsync();
        await RunMailAsync();

        var english = Assert.Single(Smtp.Mails, mail => mail.To.ToString().Contains("en@", StringComparison.Ordinal));
        var turkish = Assert.Single(Smtp.Mails, mail => mail.To.ToString().Contains("tr@", StringComparison.Ordinal));

        Assert.Equal("[Secuvara] Medium: Many failed logins from one source (server-1)", english.Subject);
        Assert.Equal("[Secuvara] Orta: Tek kaynaktan çok sayıda başarısız giriş (server-1)", turkish.Subject);
        Assert.Contains("What to do", english.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("Ne yapmalı", turkish.TextBody, StringComparison.Ordinal);
        Assert.Contains("https://secuvara.example.com:8470/incidents/1", english.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Incidents_of_an_authorized_test_are_mailed_with_a_label()
    {
        await AddRecipientAsync("a@example.com");
        await Get<Pentests>().SaveAsync(
            Admin, id: null, new PentestValues("Yearly test", Start, Start.AddDays(1), [Attacker]), Token);
        await AttackAsync();
        await RunMailAsync();

        var mail = Assert.Single(Smtp.Mails);
        Assert.StartsWith("[Secuvara] Authorized test, Medium:", mail.Subject, StringComparison.Ordinal);
        Assert.Contains("Yearly test", mail.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Mail_contains_no_log_text_account_or_request()
    {
        await AddRecipientAsync("a@example.com", digest: DigestFrequency.Daily);
        await AttackAsync();
        Time.Advance(TimeSpan.FromDays(1));
        await RunMailAsync();

        Assert.Equal(2, Smtp.Mails.Count);
        Assert.All(Smtp.Mails, mail => Assert.DoesNotContain("secret", mail.HtmlBody + mail.TextBody, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Addresses_are_only_for_technical_recipients()
    {
        await AddRecipientAsync("technical@example.com");
        await AddRecipientAsync("manager@example.com", detail: DetailLevel.Summary);
        await AttackAsync();
        await RunMailAsync();

        Assert.Contains(Attacker, Smtp.Mails.Single(m => m.To.ToString().Contains("technical", StringComparison.Ordinal)).TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Attacker, Smtp.Mails.Single(m => m.To.ToString().Contains("manager", StringComparison.Ordinal)).TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_incident_is_mailed_once_and_again_when_it_becomes_critical()
    {
        await AddRecipientAsync("a@example.com");
        await AttackAsync();
        await RunMailAsync();
        await AttackAsync();
        await RunMailAsync();
        Assert.Single(Smtp.Mails);

        await BreakInAsync();
        await RunMailAsync();
        await RunMailAsync();

        Assert.Equal(2, Smtp.Mails.Count);
        Assert.StartsWith("[Secuvara] Critical:", Smtp.Mails.Last().Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_resolved_incident_that_goes_on_is_mailed_again()
    {
        await AddRecipientAsync("a@example.com");
        await AttackAsync();
        await RunMailAsync();
        await Get<IncidentHandling>().AddAsync(Admin, 1, new IncidentDecision(IncidentStatus.Resolved), Token);

        await IngestAsync([Event(EventTypes.AuthenticationFailure, Attacker)]);
        await RunMailAsync();

        Assert.Equal(2, Smtp.Mails.Count);
    }

    [Fact]
    public async Task Less_serious_incidents_than_wanted_are_not_mailed()
    {
        await AddRecipientAsync("a@example.com", immediateFrom: Severity.Critical);
        await AddRecipientAsync("b@example.com", immediateFrom: null);
        await AttackAsync();
        await RunMailAsync();
        Assert.Empty(Smtp.Mails);

        await BreakInAsync();
        await RunMailAsync();
        Assert.Contains("a@example.com", Assert.Single(Smtp.Mails).To.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_flood_of_incidents_is_combined_within_the_hourly_limit()
    {
        await ConfigureAsync(new() { ["mail.hourlyLimit"] = "3" });
        await AddRecipientAsync("a@example.com");

        for (var i = 1; i <= 12; i++)
        {
            await AttackAsync($"203.0.113.{i}");
        }

        await BreakInAsync("203.0.113.12");
        await RunMailAsync();

        Assert.Equal(3, Smtp.Mails.Count);
        Assert.StartsWith("[Secuvara] Critical:", Smtp.Mails.First().Subject, StringComparison.Ordinal);
        Assert.Equal("[Secuvara] 10 incidents", Smtp.Mails.Last().Subject);
        Assert.Contains("203.0.113.10", Smtp.Mails.Last().TextBody, StringComparison.Ordinal);

        await AttackAsync("198.51.100.1");
        await RunMailAsync();
        Assert.Equal(3, Smtp.Mails.Count);

        Time.Advance(TimeSpan.FromMinutes(61));
        await RunMailAsync();
        Assert.Equal(4, Smtp.Mails.Count);
    }

    [Fact]
    public async Task What_was_not_mailed_yet_survives_a_restart()
    {
        await AddRecipientAsync("a@example.com");
        await AttackAsync();
        await RestartAsync();
        await RunMailAsync();

        Assert.Single(Smtp.Mails);
    }

    [Fact]
    public async Task Digests_come_on_time_even_when_nothing_happened()
    {
        Time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(3), "test", "test"));
        await AddRecipientAsync("daily@example.com", "tr", null, DigestFrequency.Daily);
        await AddRecipientAsync("weekly@example.com", "en", null, DigestFrequency.Weekly);
        await RunMailAsync();
        Assert.Empty(Smtp.Mails);

        // Thursday, 08:00 in the time zone of the server.
        Time.SetUtcNow(new(2026, 1, 8, 5, 0, 0, TimeSpan.Zero));
        await RunMailAsync();
        await RunMailAsync();
        var digest = Assert.Single(Smtp.Mails);
        Assert.Equal("[Secuvara] Güvenlik raporu", digest.Subject);
        Assert.Contains("7 Ocak 2026 08:00 ile 8 Ocak 2026 08:00 arası", digest.TextBody, StringComparison.Ordinal);
        Assert.Contains("İzlenen kaynaklarda olay görülmedi.", digest.TextBody, StringComparison.Ordinal);
        Assert.Contains("UTC+03:00", digest.TextBody, StringComparison.Ordinal);

        // Monday.
        Time.SetUtcNow(new(2026, 1, 12, 5, 0, 0, TimeSpan.Zero));
        await RunMailAsync();
        Assert.Contains(Smtp.Mails, mail => mail.To.ToString().Contains("weekly", StringComparison.Ordinal));
        Assert.Equal(3, Smtp.Mails.Count);
    }

    [Fact]
    public async Task Turning_digests_on_does_not_send_one_about_the_past()
    {
        await AddRecipientAsync("a@example.com", immediateFrom: null);
        Time.Advance(TimeSpan.FromDays(10));
        await AddRecipientAsync("a@example.com", immediateFrom: null, digest: DigestFrequency.Daily);
        await RunMailAsync();

        Assert.Empty(Smtp.Mails);
    }

    [Fact]
    public async Task Removed_recipients_get_nothing_more()
    {
        await AddRecipientAsync("a@example.com");
        await AttackAsync();
        await Get<Notifications>().QueueAsync(Token);
        await AttackAsync("198.51.100.1");

        Assert.True(await Get<RecipientAdministration>().RemoveAsync(Admin, "A@example.com", Token));
        await RunMailAsync();

        Assert.Empty(Smtp.Mails);
        Assert.False(await Get<RecipientAdministration>().RemoveAsync(Admin, "a@example.com", Token));
    }

    [Fact]
    public async Task Hostile_text_cannot_add_recipients_or_markup()
    {
        await AddRecipientAsync("a@example.com");
        var hostile = Event(EventTypes.AuthenticationFailure, Attacker) with { Host = "<b>x</b>\r\nBcc: evil@example.com" };
        await IngestAsync([.. Enumerable.Range(0, 10).Select(i => hostile with { Id = Guid.CreateVersion7(), SourceRef = $"h{i}" })]);
        await RunMailAsync();

        var mail = Assert.Single(Smtp.Mails);
        Assert.Empty(mail.Bcc);
        Assert.Single(mail.To);
        Assert.DoesNotContain("<b>", mail.HtmlBody, StringComparison.Ordinal);
    }
}
