using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Audit;
using Secuvara.Application.Mail;
using Secuvara.Infrastructure.Storage;

namespace Secuvara.Infrastructure.Mail;

/// <summary>
/// Encrypts the password with keys that are kept outside the database, so that a stolen database
/// or backup does not reveal it.
/// </summary>
internal sealed class MailPasswordStore(
    IDbContextFactory<SecuvaraDbContext> contextFactory, IDataProtectionProvider protection) : IMailPasswordStore
{
    private const string Name = "smtp";

    private readonly IDataProtector _protector = protection.CreateProtector("Secuvara.MailPassword");

    public async Task<MailPassword?> FindAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (await context.Secrets.FindAsync([Name], cancellationToken) is not { } secret)
        {
            return null;
        }

        try
        {
            var content = JsonSerializer.Deserialize<Content>(_protector.Unprotect(secret.Value))!;
            return new MailPassword(content.Host, content.Password);
        }
        catch (CryptographicException)
        {
            // The database comes from another machine. Somebody has to enter the password again.
            return null;
        }
    }

    public async Task SaveAsync(MailPassword password, AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var value = _protector.Protect(JsonSerializer.Serialize(new Content(password.Host, password.Value)));

        if (await context.Secrets.FindAsync([Name], cancellationToken) is { } secret)
        {
            secret.Value = value;
        }
        else
        {
            context.Secrets.Add(new ProtectedSecret { Name = Name, Value = value });
        }

        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(AuditEntry audit, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);

        if (await context.Secrets.FindAsync([Name], cancellationToken) is { } secret)
        {
            context.Secrets.Remove(secret);
        }

        context.AuditEntries.Add(audit);
        await context.SaveChangesAsync(cancellationToken);
    }

    private sealed record Content(string Host, string Password);
}
