using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Mail;

/// <summary>Manages who receives mail, for the command line and the web panel alike.</summary>
public sealed class RecipientAdministration(IRecipientStore store, TimeProvider timeProvider)
{
    private const int MaxRecipients = 50;
    private const int MaxNameLength = 100;

    public Task<IReadOnlyList<Recipient>> ListAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);

    /// <summary>Adds a recipient or replaces the one with the same address.</summary>
    public async Task<RecipientError> SaveAsync(
        Actor actor, RecipientValues values, CancellationToken cancellationToken)
    {
        if (MailAddresses.Parse(values.Address) is not { } address)
        {
            return RecipientError.InvalidAddress;
        }

        var name = values.Name.Trim();

        if (name.Length > MaxNameLength
            || name.Any(char.IsControl)
            || !SettingDefinition.Languages.Contains(values.Language)
            || (values.ImmediateFrom is { } severity && !Enum.IsDefined(severity))
            || !Enum.IsDefined(values.Digest)
            || !Enum.IsDefined(values.Detail))
        {
            return RecipientError.Invalid;
        }

        var existing = await store.ListAsync(cancellationToken);
        var before = existing.FirstOrDefault(recipient => recipient.Address == address);

        if (before is null && existing.Count >= MaxRecipients)
        {
            return RecipientError.TooMany;
        }

        var now = timeProvider.GetUtcNow();
        var after = new Recipient
        {
            Address = address,
            Name = name,
            Language = values.Language,
            ImmediateFrom = values.ImmediateFrom,
            Digest = values.Digest,
            Detail = values.Detail,

            // Otherwise somebody who turns digests on gets one about the past at once.
            DigestedUntilUtc = before?.Digest == values.Digest ? before.DigestedUntilUtc : now,
        };

        if (after != before)
        {
            await store.SaveAsync(
                after,
                AuditEntry.Create(
                    now, actor, AuditActions.RecipientSaved, address, before is null ? null : Describe(before), Describe(after)),
                cancellationToken);
        }

        return RecipientError.None;
    }

    /// <summary>Returns false when there is no such recipient.</summary>
    public async Task<bool> RemoveAsync(Actor actor, string address, CancellationToken cancellationToken)
    {
        address = address.Trim().ToLowerInvariant();

        if ((await store.ListAsync(cancellationToken)).FirstOrDefault(r => r.Address == address) is not { } recipient)
        {
            return false;
        }

        await store.RemoveAsync(
            address,
            AuditEntry.Create(
                timeProvider.GetUtcNow(), actor, AuditActions.RecipientRemoved, address, before: Describe(recipient)),
            cancellationToken);
        return true;
    }

    private static string Describe(Recipient recipient) =>
        $"{recipient.Name}, {recipient.Language}, {recipient.ImmediateFrom?.ToString() ?? "Never"}, {recipient.Digest}, {recipient.Detail}";
}

/// <param name="Address">Identifies the recipient.</param>
/// <param name="Name">May be empty.</param>
/// <param name="Language">The language of the mails.</param>
/// <param name="ImmediateFrom">The least serious incidents to report at once, or null for none.</param>
/// <param name="Digest">How often to send a report.</param>
/// <param name="Detail">What the mails contain.</param>
public sealed record RecipientValues(
    string Address, string Name, string Language, Severity? ImmediateFrom, DigestFrequency Digest, DetailLevel Detail);

public enum RecipientError
{
    None,
    InvalidAddress,
    Invalid,
    TooMany,
}
