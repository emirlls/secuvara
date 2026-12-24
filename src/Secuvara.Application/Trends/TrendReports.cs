using Secuvara.Application.Incidents;
using Secuvara.Application.Settings;
using Secuvara.Domain.Notifications;

namespace Secuvara.Application.Trends;

/// <summary>Compares the last days with those before.</summary>
public sealed class TrendReports(IIncidentReader incidents, ISettingsStore settings, TimeProvider timeProvider)
{
    public const int MaxDays = 90;

    public async Task<ComparedTrends> CreateAsync(int days, TimeZoneInfo zone, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(days, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(days, MaxDays);

        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

        // One more day covers the part of the first one that lies before this time of day.
        var found = await incidents.ListActiveAsync(
            new ReportPeriod(now.AddDays(-2 * days - 1), now.AddTicks(1)), cancellationToken);
        var kept = (await settings.GetAsync(cancellationToken)).Values.IncidentRetentionDays;

        return new ComparedTrends(TrendReport.Create(found, days, today, zone), IsComparable: kept >= 2 * days);
    }
}

/// <param name="Report">The numbers.</param>
/// <param name="IsComparable">Whether the incidents of the days before are still stored.</param>
public sealed record ComparedTrends(TrendReport Report, bool IsComparable);
