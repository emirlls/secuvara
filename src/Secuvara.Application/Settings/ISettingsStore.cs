using Secuvara.Application.Audit;

namespace Secuvara.Application.Settings;

public interface ISettingsStore
{
    Task<VersionedSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves the settings together with the audit entries. Returns false, and saves nothing, when
    /// the settings no longer have the expected version.
    /// </summary>
    Task<bool> TrySaveAsync(
        PanelSettings settings,
        int expectedVersion,
        IReadOnlyCollection<AuditEntry> audit,
        CancellationToken cancellationToken);
}
