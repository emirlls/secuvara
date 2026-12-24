using Secuvara.Application.Mail;

namespace Secuvara.Server.Demo;

/// <summary>Sends nothing, because a mail about an invented attack would frighten somebody.</summary>
internal sealed class DemoMailTransport : IMailTransport
{
    public Task<MailFailure?> SendAsync(MailServer server, OutgoingMail mail, CancellationToken cancellationToken) =>
        Task.FromResult<MailFailure?>(new MailFailure(MailFailureCode.Demo, IsPermanent: true));
}
