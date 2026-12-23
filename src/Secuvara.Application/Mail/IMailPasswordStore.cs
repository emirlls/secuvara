using Secuvara.Application.Audit;

namespace Secuvara.Application.Mail;

/// <summary>Keeps the password encrypted and apart from the settings, which are shown and exported.</summary>
public interface IMailPasswordStore
{
    /// <summary>Returns null when there is no password, or none that this machine can decrypt.</summary>
    Task<MailPassword?> FindAsync(CancellationToken cancellationToken);

    Task SaveAsync(MailPassword password, AuditEntry audit, CancellationToken cancellationToken);

    Task RemoveAsync(AuditEntry audit, CancellationToken cancellationToken);
}

/// <summary>
/// A password together with the server it was entered for. Whoever changes the server could
/// otherwise have the password sent to a server of their own.
/// </summary>
public sealed class MailPassword(string host, string value)
{
    public string Host { get; } = host;

    public string Value { get; } = value;

    public bool IsFor(string host) => string.Equals(Host, host, StringComparison.OrdinalIgnoreCase);
}
