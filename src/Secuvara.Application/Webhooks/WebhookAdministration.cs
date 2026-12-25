using Secuvara.Application.Access;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Webhooks;

/// <summary>Manages webhooks, for the command line and the web panel alike.</summary>
public sealed class WebhookAdministration(
    IWebhookStore store, IWebhookTransport transport, TimeProvider timeProvider)
{
    private const int MaxWebhooks = 20;
    private const int MaxNameLength = 63;

    public Task<IReadOnlyList<Webhook>> ListAsync(CancellationToken cancellationToken) => store.ListAsync(cancellationToken);

    /// <summary>Adds a webhook or replaces the one with the same name.</summary>
    public async Task<WebhookError> SaveAsync(Actor actor, WebhookValues values, CancellationToken cancellationToken)
    {
        var name = values.Name.Trim();

        if (!IsValidName(name))
        {
            return WebhookError.InvalidName;
        }

        if (!Enum.IsDefined(values.Kind)
            || !SettingDefinition.Languages.Contains(values.Language)
            || !Enum.IsDefined(values.ImmediateFrom)
            || !Enum.IsDefined(values.Detail))
        {
            return WebhookError.Invalid;
        }

        var existing = await store.ListAsync(cancellationToken);
        var before = Find(existing, name);
        var keepsAddress = string.IsNullOrWhiteSpace(values.Address);
        var address = keepsAddress ? null : WebhookAddresses.Parse(values.Address!);

        if (address is null && (before is null || !keepsAddress))
        {
            return WebhookError.InvalidAddress;
        }

        if (before is null && existing.Count >= MaxWebhooks)
        {
            return WebhookError.TooMany;
        }

        var now = timeProvider.GetUtcNow();

        // Starts without the failures of before, so that a correction is tried at once.
        var after = new Webhook
        {
            Name = before?.Name ?? name,
            Kind = values.Kind,
            Host = address?.Host ?? before!.Host,
            Language = values.Language,
            ImmediateFrom = values.ImmediateFrom,
            Detail = values.Detail,
            NextAttemptAtUtc = now,
            LastSentAtUtc = before?.LastSentAtUtc,
        };
        var description = Describe(after) + (address is not null && before is not null ? ", new address" : string.Empty);

        if (before is null || description != Describe(before))
        {
            await store.SaveAsync(
                after,
                address,
                AuditEntry.Create(
                    now, actor, AuditActions.WebhookSaved, after.Name, before is null ? null : Describe(before), description),
                cancellationToken);
        }

        return WebhookError.None;
    }

    /// <summary>Returns false when there is no such webhook.</summary>
    public async Task<bool> RemoveAsync(Actor actor, string name, CancellationToken cancellationToken)
    {
        if (Find(await store.ListAsync(cancellationToken), name) is not { } webhook)
        {
            return false;
        }

        await store.RemoveAsync(
            webhook.Name,
            AuditEntry.Create(
                timeProvider.GetUtcNow(), actor, AuditActions.WebhookRemoved, webhook.Name, before: Describe(webhook)),
            cancellationToken);
        return true;
    }

    /// <summary>Sends a message now and says how it went. Returns null when there is no such webhook.</summary>
    public async Task<WebhookTestResult?> SendTestAsync(string name, CancellationToken cancellationToken)
    {
        if (Find(await store.ListAsync(cancellationToken), name) is not { } webhook)
        {
            return null;
        }

        var failure = await store.FindAddressAsync(webhook.Name, cancellationToken) is { } address
            ? await transport.SendAsync(address, WebhookWriter.WriteTest(webhook), cancellationToken)
            : new WebhookFailure(WebhookFailureCode.AddressMissing);

        if (failure is null)
        {
            // What waited because of an earlier failure is due now.
            await store.SaveAttemptAsync(webhook.Sent(timeProvider.GetUtcNow()), cancellationToken);
        }

        return new WebhookTestResult(failure);
    }

    private static Webhook? Find(IReadOnlyList<Webhook> webhooks, string name) =>
        webhooks.FirstOrDefault(webhook => string.Equals(webhook.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    // The name is part of an address of the panel.
    private static bool IsValidName(string name) =>
        name.Length is > 0 and <= MaxNameLength
        && char.IsLetterOrDigit(name[0])
        && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.');

    private static string Describe(Webhook webhook) =>
        $"{webhook.Kind}, {webhook.Host}, {webhook.Language}, {webhook.ImmediateFrom}, {webhook.Detail}";
}

/// <param name="Name">Identifies the webhook.</param>
/// <param name="Kind">How messages have to look.</param>
/// <param name="Address">Where to post messages, or null to keep the address.</param>
/// <param name="Language">The language of the messages.</param>
/// <param name="ImmediateFrom">The least serious incidents to report.</param>
/// <param name="Detail">What the messages contain.</param>
public sealed record WebhookValues(
    string Name, WebhookKind Kind, string? Address, string Language, Severity ImmediateFrom, DetailLevel Detail);

/// <param name="Failure">Null when the other side accepted the message.</param>
public sealed record WebhookTestResult(WebhookFailure? Failure);

public enum WebhookError
{
    None,
    InvalidName,
    InvalidAddress,
    Invalid,
    TooMany,
}
