namespace Secuvara.Application.Mail;

/// <summary>Sends what is in the queue.</summary>
public sealed class MailDelivery(
    IMailQueue queue, MailAdministration administration, IMailTransport transport, TimeProvider timeProvider)
{
    public async Task SendDueAsync(CancellationToken cancellationToken)
    {
        var due = await queue.ListDueAsync(timeProvider.GetUtcNow(), cancellationToken);

        if (due.Count == 0)
        {
            return;
        }

        var (server, serverFailure) = await administration.FindServerAsync(cancellationToken);

        if (server is null && serverFailure is null)
        {
            // Nobody has set up mail. The queue waits until somebody does.
            return;
        }

        foreach (var mail in due)
        {
            var wasServerFailure = mail.Failure is { } code && MailFailure.ServerCodes.Contains(code);

            // When the server is down, the others would only wait for the same timeout again.
            var failure = serverFailure ?? await transport.SendAsync(server!, mail, cancellationToken);
            var now = timeProvider.GetUtcNow();

            if (failure is null)
            {
                mail.MarkSent(now);
            }
            else
            {
                mail.MarkFailed(failure, now);
                serverFailure = failure.ConcernsServer ? failure : null;
            }

            await queue.SaveAttemptAsync(mail, cancellationToken);

            if (failure is null && wasServerFailure)
            {
                await queue.ResumeAsync(now, cancellationToken);
            }
        }
    }
}
