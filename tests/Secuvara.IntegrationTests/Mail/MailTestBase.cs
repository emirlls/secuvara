using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Secuvara.Application.Access;
using Secuvara.Application.Blocking;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Mail;
using Secuvara.Application.Reports;
using Secuvara.Application.Sensors;
using Secuvara.Application.Settings;
using Secuvara.Application.Testing;
using Secuvara.Application.Threats;
using Secuvara.Application.Webhooks;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Events;
using Secuvara.Domain.Notifications;
using Secuvara.Infrastructure;

namespace Secuvara.IntegrationTests.Mail;

/// <summary>Everything between an event and a mail server, with a clock that the test controls.</summary>
public abstract class MailTestBase : IAsyncLifetime
{
    protected const string Attacker = "203.0.113.7";

    /// <summary>A Wednesday.</summary>
    protected static readonly DateTimeOffset Start = new(2026, 1, 7, 12, 0, 0, TimeSpan.Zero);

    protected static readonly Actor Admin = new("admin");

    private readonly string _directory = Directory.CreateTempSubdirectory("scv-").FullName;
    private int _reference;

    protected FakeTimeProvider Time { get; } = new(Start);

    internal FakeSmtpServer Smtp { get; } = new();

    protected ServiceProvider Services { get; private set; } = null!;

    protected string DatabasePath => Path.Combine(_directory, "secuvara.db");

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await StartAsync();
        await ConfigureAsync(new()
        {
            ["smtp.host"] = "localhost",
            ["smtp.port"] = $"{Smtp.Port}",
            ["smtp.user"] = FakeSmtpServer.User,
            ["smtp.senderAddress"] = FakeSmtpServer.User,
            ["smtp.certificateAuthority"] = Smtp.Authority,
        });
        Assert.True(await Get<MailAdministration>().SetPasswordAsync(Admin, FakeSmtpServer.Password, Token));
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        await Smtp.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
        GC.SuppressFinalize(this);
    }

    protected T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    protected async Task ConfigureAsync(Dictionary<string, string> values) =>
        Assert.Equal(
            SettingsChangeStatus.Saved,
            (await Get<SettingsAdministration>().ChangeAsync(Admin, values, seenVersion: null, Token)).Status);

    protected async Task AddRecipientAsync(
        string address,
        string language = "en",
        Severity? immediateFrom = Severity.Medium,
        DigestFrequency digest = DigestFrequency.Never,
        DetailLevel detail = DetailLevel.Technical) =>
        Assert.Equal(
            RecipientError.None,
            await Get<RecipientAdministration>().SaveAsync(
                Admin, new RecipientValues(address, "Name", language, immediateFrom, digest, detail), Token));

    /// <summary>Reports ten failed logins, which are an incident of medium severity.</summary>
    protected Task AttackAsync(string ip = Attacker) => IngestAsync(
        [.. Enumerable.Range(0, 10).Select(_ => Event(EventTypes.AuthenticationFailure, ip))]);

    /// <summary>Makes the incident critical.</summary>
    protected Task BreakInAsync(string ip = Attacker) => IngestAsync([Event(EventTypes.AuthenticationSuccess, ip)]);

    protected Task IngestAsync(SecurityEvent[] events) =>
        Get<EventIngestion>().IngestAsync(EventSource.Local("journal/sshd"), $"{_reference}", events, Token);

    /// <summary>Does what the server does every few seconds.</summary>
    protected async Task RunMailAsync()
    {
        await Get<Notifications>().QueueAsync(Token);
        await Get<MailDelivery>().SendDueAsync(Token);
    }

    protected SecurityEvent Event(string type, string ip) => new()
    {
        Id = Guid.CreateVersion7(),
        Type = type,
        OccurredAtUtc = Time.GetUtcNow(),
        ObservedAtUtc = Time.GetUtcNow(),
        Source = "journal/sshd",
        SourceRef = $"{++_reference}",
        Host = "server-1",
        SourceIp = ip,
        User = "secret-user",
        Excerpt = "secret-excerpt",
        Target = "secret-target",
    };

    protected async Task RestartAsync()
    {
        await StopAsync();
        await StartAsync();
    }

    private async Task StartAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(Time)
            .AddSingleton<EventIngestion>()
            .AddSingleton<AlertQueue>()
            .AddSingleton<SelfTests>()
            .AddSingleton<KnownThreats>()
            .AddSingleton<Pentests>()
            .AddSingleton<SensorMonitor>()
            .AddSingleton<SensorDirectory>()
            .AddSingleton<SettingsAdministration>()
            .AddSingleton<IncidentHandling>()
            .AddSingleton(new Edition(IsDemo: false))
            .AddSingleton<SecurityReports>()
            .AddSingleton<MailWriter>()
            .AddSingleton<Notifications>()
            .AddSingleton<MailAdministration>()
            .AddSingleton<MailDelivery>()
            .AddSingleton<RecipientAdministration>()
            .AddSingleton<WebhookWriter>()
            .AddSingleton<WebhookAdministration>()
            .AddSingleton<WebhookDelivery>()
            .AddSingleton(new PanelLink(new Uri("https://secuvara.example.com:8470")))
            .AddInfrastructure(_directory);
        services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_directory, "keys")));

        Services = services.BuildServiceProvider();
        await Services.PrepareDatabaseAsync(Token);
    }

    private async Task StopAsync()
    {
        await Services.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }
}
