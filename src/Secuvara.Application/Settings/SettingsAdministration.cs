using Secuvara.Application.Access;
using Secuvara.Application.Audit;

namespace Secuvara.Application.Settings;

/// <summary>Changes settings for the command line and the web panel alike.</summary>
public sealed class SettingsAdministration(ISettingsStore store, TimeProvider timeProvider)
{
    public Task<VersionedSettings> GetAsync(CancellationToken cancellationToken) => store.GetAsync(cancellationToken);

    /// <summary>Saves all changes or, when one of them is not valid, none.</summary>
    /// <param name="actor">Who makes the change.</param>
    /// <param name="changes">New values by setting key.</param>
    /// <param name="seenVersion">The version the change is based on, or null to apply it to any version.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<SettingsChange> ChangeAsync(
        Actor actor,
        IReadOnlyDictionary<string, string> changes,
        int? seenVersion,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var (before, version) = await store.GetAsync(cancellationToken);

            if (seenVersion is not null && seenVersion != version)
            {
                return new SettingsChange(SettingsChangeStatus.Conflict);
            }

            var after = before;
            List<AuditEntry> audit = [];

            foreach (var (key, value) in changes)
            {
                if (SettingDefinition.Find(key) is not { } definition)
                {
                    return new SettingsChange(SettingsChangeStatus.Unknown, key);
                }

                if (definition.Change(after, value) is not { } changed)
                {
                    return new SettingsChange(SettingsChangeStatus.Invalid, key);
                }

                if (definition.Get(before) != definition.Get(changed))
                {
                    audit.Add(Entry(
                        actor, AuditActions.SettingChanged, key, definition.Describe(before), definition.Describe(changed)));
                }

                after = changed;
            }

            if (audit.Count == 0 || await store.TrySaveAsync(after, version, audit, cancellationToken))
            {
                return new SettingsChange(SettingsChangeStatus.Saved);
            }
        }
    }

    private AuditEntry Entry(Actor actor, string action, string target, string before, string after) =>
        AuditEntry.Create(timeProvider.GetUtcNow(), actor, action, target, before, after);
}

public enum SettingsChangeStatus
{
    Saved,

    /// <summary>Somebody else changed the settings in the meantime.</summary>
    Conflict,
    Unknown,
    Invalid,
}

/// <param name="Key">The setting that was refused.</param>
public sealed record SettingsChange(SettingsChangeStatus Status, string? Key = null);
