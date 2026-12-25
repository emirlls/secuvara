using Secuvara.Application.Documents;
using Secuvara.Application.Incidents;
using Secuvara.Application.Reports;
using Secuvara.Application.Sensors;
using Secuvara.Domain.Events;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Notifications;
using Secuvara.Domain.Sensors;

namespace Secuvara.IntegrationTests.Mail;

public sealed class ReportTests : MailTestBase
{
    private SecurityReports Reports => Get<SecurityReports>();

    [Fact]
    public async Task Sums_up_the_period()
    {
        await AttackAsync();
        await BreakInAsync();
        await AttackAsync("198.51.100.1");

        Time.Advance(TimeSpan.FromMinutes(1));
        var text = await WriteAsync(days: 7);

        Assert.Contains("Critical incidents: 1.", text, StringComparison.Ordinal);
        Assert.Contains("Severity: Critical, In this period: 1, Open now: 1", text, StringComparison.Ordinal);
        Assert.Contains("Service: SSH, Machine: server-1, Incidents: 2", text, StringComparison.Ordinal);
        Assert.Contains("Kind: Many failed logins from one source, Incidents: 2, Rules: AUTH-001", text, StringComparison.Ordinal);
        Assert.Contains("Incidents waiting for a decision: 2.", text, StringComparison.Ordinal);
        Assert.Contains("What to do", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaves_out_what_happened_before()
    {
        await AttackAsync();
        Time.Advance(TimeSpan.FromDays(3));

        var text = await WriteAsync(days: 1);

        Assert.Contains("No incident was seen in the watched sources.", text, StringComparison.Ordinal);
        Assert.Contains("Incidents waiting for a decision: 1.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_blind_spots()
    {
        Assert.Contains("nothing is being watched", await WriteAsync(days: 1), StringComparison.Ordinal);

        Assert.True(SoftwareVersion.TryParse("1.0.0", out var version));
        Get<SensorMonitor>().RecordHeartbeat(JoinedSensor.LocalId, version, [new("journal/sshd", SourceState.PermissionDenied)]);
        Assert.Contains("SSH: the sensor is not allowed to read it.", await WriteAsync(days: 1), StringComparison.Ordinal);

        Get<SensorMonitor>().RecordHeartbeat(JoinedSensor.LocalId, version, [new("journal/sshd", SourceState.Working)]);
        Assert.Contains("Every source that is set up could be read", await WriteAsync(days: 1), StringComparison.Ordinal);
    }

    [Fact]
    public async Task False_alarms_are_not_highlighted()
    {
        await AttackAsync();
        await Get<IncidentHandling>().AddAsync(Admin, 1, new IncidentDecision(IncidentStatus.FalsePositive), Token);

        Time.Advance(TimeSpan.FromMinutes(1));
        Assert.DoesNotContain("Most serious incidents", await WriteAsync(days: 1), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Csv_lists_every_incident_and_disarms_formulas()
    {
        var hostile = Event(EventTypes.AuthenticationFailure, Attacker) with { Host = "=cmd|' /C calc'!A0" };
        await IngestAsync([.. Enumerable.Range(0, 10).Select(i => hostile with { Id = Guid.CreateVersion7(), SourceRef = $"h{i}" })]);

        Time.Advance(TimeSpan.FromMinutes(1));
        var english = await ExportAsync("en");
        var turkish = await ExportAsync("tr");

        Assert.StartsWith("ID,Incident,Severity,", english, StringComparison.Ordinal);
        Assert.Contains($"1,Many failed logins from one source,Medium,New,Attempted,{Attacker},'=cmd|' /C calc'!A0,2026-01-07 12:00:00,", english, StringComparison.Ordinal);
        Assert.StartsWith("ID;Olay;Önem;", turkish, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void Refuses_periods_that_make_no_sense(int days) => Assert.Null(Reports.LastDays(days));

    private async Task<string> WriteAsync(int days) => TextFormat.Write(
        await Reports.CreateAsync(Reports.LastDays(days)!, "en", DetailLevel.Technical, Token));

    private Task<string> ExportAsync(string language) => Reports.ExportAsync(
        Admin, Reports.LastDays(1)!, ReportFormat.Csv, language, DetailLevel.Technical, Token);
}
