using System.Globalization;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Secuvara.Application.Detection;
using Secuvara.Application.Incidents;
using Secuvara.Application.Settings;
using Secuvara.Application.Users;
using Secuvara.Cli;
using Secuvara.Contracts;
using Secuvara.Contracts.Ipc;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.IntegrationTests.Backups;
using Secuvara.Server.Storage;
using Secuvara.Server.Workers;

namespace Secuvara.IntegrationTests;

/// <summary>Setting up, checking and moving a configuration, as somebody would after the installation.</summary>
public sealed class SetupTests : IAsyncLifetime
{
    private const string Password = "correct horse battery staple";

    private readonly TestEndpoint _test = new();
    private readonly InstalledServer _services;
    private readonly DirectoryInfo _config = Directory.CreateTempSubdirectory("scv-");
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly Queue<string> _answers = new();
    private readonly Queue<string> _secrets = new();
    private bool _isInteractive;

    public SetupTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        _services = new InstalledServer(_test);

        // As the installer does it. Others may be allowed to use the temporary folder.
        PrivateDirectory.Prepare(_config.FullName);
    }

    public static bool IsLinux => OperatingSystem.IsLinux();

    public static bool IsWindows => OperatingSystem.IsWindows();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string StartupFile => Path.Combine(_config.FullName, "secuvara.json");

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _output.DisposeAsync();
        await _error.DisposeAsync();
        _config.Delete(recursive: true);
        _test.Dispose();
    }

    [Fact]
    public async Task The_questions_start_the_server_and_set_everything_up()
    {
        _isInteractive = true;
        Answer("tr", "admin", "", "mail.example.com", "alerts", "", "", "alerts@example.com", "boss@example.com");
        Type(Password, Password, "mail secret", "mail secret");

        await RunAsync(ExitCode.Success, "setup");

        Assert.Equal([$"start {ServiceNames.Server}", $"start {ServiceNames.Sensor}"], _services.Changes);
        var settings = await GetSettingsAsync();
        Assert.Equal(("tr", "mail.example.com", 587), (settings.Language, settings.SmtpHost, settings.SmtpPort));
        Assert.True(settings.ChecksForUpdates);
        Assert.Contains("http://localhost:8470", _output.ToString(), StringComparison.Ordinal);
        await RunAsync(ExitCode.Success, "smtp", "status");
        Assert.Matches(@"Password\s+stored", _output.ToString());
        await RunAsync(ExitCode.Success, "recipient", "list");
        Assert.Matches(@"boss@example\.com\s+tr", _output.ToString());
        await RunAsync(ExitCode.Success, "user", "list");
        Assert.Matches(@"admin\s+Administrator", _output.ToString());
        Assert.Empty(_error.ToString());
    }

    [Fact]
    public async Task A_question_is_asked_again_after_a_wrong_answer()
    {
        _isInteractive = true;
        Answer("xx", "en", "admin", "admin", "admin", "maybe", "off", "");
        Type("short", "short", Password, "something else", Password, Password);

        await RunAsync(ExitCode.Success, "setup");

        var errors = _error.ToString();
        Assert.False((await GetSettingsAsync()).ChecksForUpdates);
        Assert.Contains("'language' does not accept this value", errors, StringComparison.Ordinal);
        Assert.Contains("at least 12 characters", errors, StringComparison.Ordinal);
        Assert.Contains("two passwords are different", errors, StringComparison.Ordinal);
        Assert.Empty(_answers);
    }

    [Fact]
    public async Task Without_anybody_to_answer_setup_ends() => await RunAsync(ExitCode.InvalidUsage, "setup");

    [Fact]
    public async Task A_file_answers_the_questions_and_can_be_used_again()
    {
        var file = Write("setup.json", """
            {
              "settings": { "smtp.host": "mail.example.com", "smtp.user": "alerts", "smtp.senderAddress": "a@example.com" },
              "administrator": "admin",
              "recipients": ["boss@example.com"]
            }
            """);
        Type(Password, "mail secret", Password, "mail secret");

        await RunAsync(ExitCode.Success, "setup", "--config", file);
        await RunAsync(ExitCode.Success, "setup", "--config", file);

        Assert.Contains("admin exists already", _output.ToString(), StringComparison.Ordinal);
        Assert.Equal("mail.example.com", (await GetSettingsAsync()).SmtpHost);
        Assert.Empty(_secrets);
    }

    [Theory]
    [InlineData("""{ "administrater": "admin" }""")]
    [InlineData("""{ "settings": { "smtp.port": 25 } }""")]
    [InlineData("{ nonsense")]
    public async Task A_mistake_in_the_file_is_found_before_anything_happens(string content)
    {
        await RunAsync(ExitCode.InvalidValue, "setup", "--config", Write("setup.json", content));

        Assert.Empty(_services.Changes);
    }

    [Fact]
    public async Task Exported_settings_can_be_imported_after_a_look_at_the_differences()
    {
        Start();
        var file = Path.Combine(_config.FullName, "settings.json");
        await RunAsync(ExitCode.Success, "config", "set", "retention.incidents", "90");
        await RunAsync(ExitCode.Success, "config", "export", file);
        await RunAsync(ExitCode.Success, "config", "import", file);
        Assert.Contains("the same already", _output.ToString(), StringComparison.Ordinal);
        await RunAsync(ExitCode.Success, "config", "set", "retention.incidents", "30");

        Answer("no");
        await RunAsync(ExitCode.Canceled, "config", "import", file);
        Assert.Equal(30, (await GetSettingsAsync()).IncidentRetentionDays);
        Assert.Matches(@"retention\.incidents\s+30\s+90", _output.ToString());

        Answer("yes");
        await RunAsync(ExitCode.Success, "config", "import", file);
        Assert.Equal(90, (await GetSettingsAsync()).IncidentRetentionDays);
    }

    [Fact]
    public async Task An_export_contains_no_secret()
    {
        Start();
        var file = Path.Combine(_config.FullName, "settings.json");
        await RunAsync(ExitCode.Success, "config", "set", "smtp.host", "mail.example.com");
        Type("mail secret");
        await RunAsync(ExitCode.Success, "smtp", "set-password");

        await RunAsync(ExitCode.Success, "config", "export", file);

        Assert.DoesNotContain("secret", await File.ReadAllTextAsync(file, Token), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "schemaVersion": 1, "settings": { "language": "tr", "retention.events": "99" } }""", "1-30")]
    [InlineData("""{ "schemaVersion": 1, "settings": { "language": "tr", "retention.evens": "9" } }""", "retention.evens")]
    [InlineData("""{ "schemaVersion": 2, "settings": { "language": "tr" } }""", "schemaVersion")]
    [InlineData("""{ "settings": { "language": "tr" } }""", "schemaVersion")]
    public async Task An_import_with_a_mistake_changes_nothing(string content, string expected)
    {
        Start();

        await RunAsync(ExitCode.InvalidValue, "config", "import", Write("settings.json", content), "--yes");

        Assert.Contains(expected, _error.ToString(), StringComparison.Ordinal);
        Assert.Equal("en", (await GetSettingsAsync()).Language);
    }

    [Theory]
    [InlineData("""{ "panel": { "port": 9000 }, "sensor": { "webFolders": [] } }""", ExitCode.Success)]
    [InlineData("""{ "panel": { "address": "0.0.0.0" } }""", ExitCode.InvalidValue)]
    [InlineData("""{ "panel": { "certificatePath": "missing.pem", "certificateKeyPath": "missing.key" } }""", ExitCode.InvalidValue)]
    [InlineData("""{ "sensor": { "webFolders": ["www"] } }""", ExitCode.InvalidValue)]
    [InlineData("""{ "pannel": { "port": 9000 } }""", ExitCode.InvalidValue)]
    [InlineData("{ nonsense", ExitCode.InvalidValue)]
    public async Task The_startup_file_is_checked_without_the_server(string content, int expected)
    {
        await RunAsync(expected, "config", "validate", Write("draft.json", content));
        Write("secuvara.json", content);
        await RunAsync(expected, "config", "validate");
    }

    [Fact]
    public async Task A_missing_startup_file_is_fine_unless_it_was_asked_for()
    {
        await RunAsync(ExitCode.Success, "config", "validate");
        await RunAsync(ExitCode.InvalidValue, "config", "validate", Path.Combine(_config.FullName, "missing.json"));
    }

    [Fact]
    public async Task A_rule_file_is_checked()
    {
        Start();
        const string Rule = """
            id: OWN-001
            version: 1
            type: match
            event: visibility.lost
            groupBy: host
            cooldown: 1h
            severity: high
            confidence: high
            stage: none
            outcome: unknown
            """;

        await RunAsync(ExitCode.InvalidValue, "rules", "validate", Write("bad.yaml", Rule + "\nseverety: low"));
        await RunAsync(ExitCode.InvalidValue, "rules", "validate", Write("bad.yaml", Rule.Replace("1h", "1 hour", StringComparison.Ordinal)));
        Assert.Contains("'cooldown' must be a duration", _error.ToString(), StringComparison.Ordinal);
        await RunAsync(ExitCode.InvalidValue, "rules", "validate", Path.Combine(_config.FullName, "missing.yaml"));
        await RunAsync(ExitCode.Success, "rules", "validate", Write("good.yaml", Rule));
    }

    [Fact]
    public async Task A_user_is_created_with_a_password_that_is_no_argument()
    {
        Start();
        Type(Password, "short", Password, string.Empty);

        await RunAsync(ExitCode.Success, "user", "create", "ayse", "--role", "analyst");
        await RunAsync(ExitCode.InvalidValue, "user", "create", "mehmet", "--role", "viewer");
        await RunAsync(ExitCode.InvalidValue, "user", "create", "ayse", "--role", "viewer");
        await RunAsync(ExitCode.InvalidValue, "user", "create", "mehmet", "--role", "viewer");
        await RunAsync(ExitCode.InvalidUsage, "user", "create", "mehmet");

        using var client = IpcChannel.Create(_test.Endpoint);
        var users = await new Management.ManagementClient(client).ListUsersAsync(new ListUsersRequest(), cancellationToken: Token);
        Assert.Equal(("ayse", Role.Analyst), (Assert.Single(users.Users).Name, users.Users[0].Role));
        Assert.Contains("ayse is already in use", _error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_doctor_finds_nothing_wrong_with_a_working_installation()
    {
        Start();
        _services.IsSensorRunning = true;
        await ReportAsync(SourceState.Working);

        await RunAsync(ExitCode.Success, "doctor");

        Assert.Contains("Problems: 0. Warnings: 3.", _output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_doctor_names_what_is_broken()
    {
        Start();
        Write("secuvara.json", """{ "pannel": {} }""");
        await ReportAsync(SourceState.PermissionDenied);

        await RunAsync(ExitCode.ProblemsFound, "doctor", "--json");

        Assert.Equal(["sensor/journal/sshd", "sensorService", "startupFile"], FindProblems());
    }

    [Fact]
    public async Task The_doctor_works_without_the_server()
    {
        await RunAsync(ExitCode.ProblemsFound, "doctor", "--json");

        Assert.Equal(["sensorService", "server", "serverService"], FindProblems());
    }

    [Theory(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    [InlineData(FileSystemRights.Read, false)]
    [InlineData(FileSystemRights.Modify, true)]
    [SupportedOSPlatform("windows")]
    public async Task On_Windows_others_may_read_the_configuration_but_not_change_it(FileSystemRights rights, bool isProblem)
    {
        var security = _config.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, domainSid: null), rights, AccessControlType.Allow));
        _config.SetAccessControl(security);

        await RunAsync(ExitCode.ProblemsFound, "doctor", "--json");

        Assert.Equal(isProblem, FindProblems().Contains("configFolder"));
    }

    [Fact(SkipUnless = nameof(IsLinux), Skip = "Linux only")]
    [UnsupportedOSPlatform("windows")]
    public async Task On_Linux_the_doctor_finds_folders_that_others_can_open()
    {
        Start();
        File.SetUnixFileMode(_test.DataDirectory, File.GetUnixFileMode(_test.DataDirectory) | UnixFileMode.OtherRead);
        File.SetUnixFileMode(_config.FullName, File.GetUnixFileMode(_config.FullName) | UnixFileMode.OtherWrite);

        await RunAsync(ExitCode.ProblemsFound, "doctor", "--json");

        Assert.Superset(new HashSet<string>(["configFolder", "dataFolder"]), FindProblems().ToHashSet());
    }

    [Fact]
    public async Task Too_little_storage_becomes_one_incident_a_day()
    {
        Start();
        var store = _services.Server.GetService<ISettingsStore>();
        var settings = await store.GetAsync(Token);
        await store.TrySaveAsync(settings.Values with { StorageLimitGigabytes = 0 }, settings.Version, [], Token);
        using var worker = new StorageWorker(
            _services.Server.GetService<StorageLimit>(),
            _services.Server.GetService<EventIngestion>(),
            TimeProvider.System,
            _services.Server.GetService<Microsoft.Extensions.Logging.ILogger<StorageWorker>>());

        await worker.CheckAsync(Token);
        await worker.CheckAsync(Token);

        var incidents = _services.Server.GetService<IIncidentReader>();
        var incident = Assert.Single(await incidents.ListAsync(10, Token));
        Assert.Equal(["SELF-003"], incident.RuleIds);
        Assert.Single((await incidents.FindAsync(incident.Incident.Id, Token))!.Evidence);
    }

    private void Start() => _services.Start(ServiceNames.Server);

    private void Answer(params string[] answers) => Array.ForEach(answers, _answers.Enqueue);

    private void Type(params string[] secrets) => Array.ForEach(secrets, _secrets.Enqueue);

    private async Task<PanelSettings> GetSettingsAsync() =>
        (await _services.Server.GetService<ISettingsStore>().GetAsync(Token)).Values;

    private async Task ReportAsync(SourceState state)
    {
        using var channel = IpcChannel.Create(_test.Endpoint);
        await new SensorGateway.SensorGatewayClient(channel).SendHeartbeatAsync(
            new HeartbeatRequest
            {
                SensorVersion = "1.0.0",
                Sources = { new SourceStatus { Name = "journal/sshd", State = state } },
            },
            cancellationToken: Token);
    }

    private IEnumerable<string> FindProblems()
    {
        using var report = JsonDocument.Parse(_output.ToString());

        return [.. report.RootElement.GetProperty("findings").EnumerateArray()
            .Where(finding => finding.GetProperty("state").GetString() == "problem")
            .Select(finding => finding.GetProperty("id").GetString()!)
            .Order(StringComparer.Ordinal)];
    }

    private string Write(string name, string content)
    {
        var path = Path.Combine(_config.FullName, name);
        File.WriteAllText(path, content);
        return path;
    }

    private async Task RunAsync(int expected, params string[] args)
    {
        var machine = LocalMachine.Current with
        {
            ReadSecret = _ => _secrets.TryDequeue(out var secret) ? secret : string.Empty,
            ReadLine = _ => _answers.TryDequeue(out var answer) ? answer : null,
            Services = _services,
            DataDirectory = _test.DataDirectory,
            ConnectionFile = Path.Combine(_config.FullName, "sensor-connection.json"),
            StartupFile = StartupFile,
            IsInteractive = _isInteractive,
        };
        var actual = await CommandLine.RunAsync(args, _test.Endpoint, _output, _error, Token, machine);

        Assert.True(expected == actual, $"{string.Join(' ', args)}: {actual}\n{_error}\n{_output}");
    }
}
