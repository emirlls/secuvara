using Secuvara.Application.Mail;

namespace Secuvara.UnitTests.Mail;

public sealed class OutgoingMailTests
{
    private static readonly DateTimeOffset s_now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Waits_longer_after_every_failure_and_gives_up_after_two_days()
    {
        var mail = Mail();
        var now = s_now;
        List<TimeSpan> delays = [];

        while (mail.State == MailState.Waiting)
        {
            mail.MarkFailed(new MailFailure(MailFailureCode.Unreachable), now);
            delays.Add(mail.NextAttemptAtUtc - now);
            now = mail.NextAttemptAtUtc;
        }

        Assert.Equal(
            [1, 5, 15, 30, 60, 60], delays.Take(6).Select(delay => (int)delay.TotalMinutes));
        Assert.Equal(MailState.Failed, mail.State);
        Assert.InRange(now - s_now, TimeSpan.FromHours(40), TimeSpan.FromHours(50));
    }

    [Fact]
    public void Gives_up_at_once_when_the_server_will_never_accept_it()
    {
        var mail = Mail();

        mail.MarkFailed(new MailFailure(MailFailureCode.RecipientRefused, "550 no such user", IsPermanent: true), s_now);

        Assert.Equal(MailState.Failed, mail.State);
        Assert.Equal("550 no such user", mail.FailureDetail);
    }

    [Fact]
    public void Forgets_its_content_once_it_is_sent()
    {
        var mail = Mail();
        mail.MarkFailed(new MailFailure(MailFailureCode.Unreachable), s_now);

        mail.MarkSent(s_now);

        Assert.Equal((MailState.Sent, s_now), (mail.State, mail.SentAtUtc));
        Assert.Equal((string.Empty, string.Empty), (mail.Html, mail.Text));
        Assert.Null(mail.Failure);
    }

    private static OutgoingMail Mail() =>
        OutgoingMail.Create("a@example.com", "A", MailKind.Notice, new MailContent("Subject", "<p>", "text"), s_now);
}
