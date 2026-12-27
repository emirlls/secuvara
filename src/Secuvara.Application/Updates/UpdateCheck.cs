using Secuvara.Application.Settings;
using Secuvara.Domain.Sensors;

namespace Secuvara.Application.Updates;

/// <summary>
/// Asks once a day whether there is a newer version, if an administrator turned that on. Nothing is
/// ever installed. The answer is kept in memory, so a restart asks again.
/// </summary>
/// <param name="running">The version of this server.</param>
/// <param name="source">Who knows the newest version.</param>
/// <param name="settings">Whether to ask at all.</param>
/// <param name="timeProvider">Provides the time.</param>
public sealed class UpdateCheck(
    SoftwareVersion running, IReleaseSource source, ISettingsStore settings, TimeProvider timeProvider)
{
    private static readonly TimeSpan s_interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan s_retryDelay = TimeSpan.FromHours(1);

    private volatile SoftwareVersion? _newer;
    private DateTimeOffset _nextAttemptAt;

    /// <summary>Where a person finds the package and what changed.</summary>
    public static Uri Page { get; } = new("https://github.com/emirlls/secuvara/releases/latest");

    /// <summary>The newer version, or null when there is none or nobody asked.</summary>
    public SoftwareVersion? Newer => _newer;

    /// <summary>Whether nobody answered at the last attempt.</summary>
    public bool HasFailed { get; private set; }

    /// <summary>Not safe for concurrent use.</summary>
    public async Task RunDueAsync(CancellationToken cancellationToken)
    {
        if (!(await settings.GetAsync(cancellationToken)).Values.ChecksForUpdates)
        {
            // Whoever turns it on again wants an answer now.
            (_newer, _nextAttemptAt, HasFailed) = (null, default, false);
            return;
        }

        var now = timeProvider.GetUtcNow();

        if (now < _nextAttemptAt)
        {
            return;
        }

        if (await source.FindLatestAsync(cancellationToken) is not { } latest)
        {
            (_nextAttemptAt, HasFailed) = (now + s_retryDelay, true);
            return;
        }

        _newer = latest.IsNewerThan(running) ? latest : null;
        (_nextAttemptAt, HasFailed) = (now + s_interval, false);
    }
}
