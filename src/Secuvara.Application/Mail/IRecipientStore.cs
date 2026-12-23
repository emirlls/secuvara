using Secuvara.Application.Audit;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Mail;

public interface IRecipientStore
{
    /// <summary>Returns the recipients in the order of their addresses.</summary>
    Task<IReadOnlyList<Recipient>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds a recipient or replaces the one with the same address.</summary>
    Task SaveAsync(Recipient recipient, AuditEntry audit, CancellationToken cancellationToken);

    /// <summary>Removes a recipient and everything that was not sent to them yet.</summary>
    Task RemoveAsync(string address, AuditEntry audit, CancellationToken cancellationToken);
}
