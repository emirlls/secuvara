using System.Globalization;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Secuvara.Application.Sensors;
using Secuvara.Cli;
using Secuvara.Cli.Services;
using Secuvara.Contracts;
using Secuvara.Contracts.Remote;

namespace Secuvara.IntegrationTests;

/// <summary>Uses the commands on both machines, as a person would.</summary>
public sealed class JoinCommandTests : IAsyncLifetime
{
    private readonly TestEndpoint _test = new();
    private readonly DirectoryInfo _config = Directory.CreateTempSubdirectory("scv-");
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private readonly FakeServices _services = new();
    private RunningServer _server = null!;
    private string _secret = string.Empty;

    public JoinCommandTests() => CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static bool IsWindows => OperatingSystem.IsWindows();

    public static bool IsLinux => OperatingSystem.IsLinux();

    private string ConnectionFile => Path.Combine(_config.FullName, "sensor-connection.json");

    private string Address => _server.SensorAddress!.Authority;

    public async ValueTask InitializeAsync() =>
        _server = await RunningServer.StartAsync(_test, sensors: RemoteMachine.Listener);

    public async ValueTask DisposeAsync()
    {
        await _server.DisposeAsync();
        await _output.DisposeAsync();
        await _error.DisposeAsync();
        _config.Delete(recursive: true);
        _test.Dispose();
    }

    [Fact]
    public async Task A_machine_joins_reports_its_status_and_leaves()
    {
        _secret = await AddAsync("web-1");

        Assert.Contains("called web-1", await RunAsync(ExitCode.Success, "join", Address, "--yes"), StringComparison.Ordinal);
        Assert.Equal(
            [
                $"allow {ServiceNames.Sensor} 127.0.0.1",
                $"stop {ServiceNames.Sensor}", $"stop {ServiceNames.Server}",
                $"start {ServiceNames.Server}", $"start {ServiceNames.Sensor}",
            ],
            _services.Changes);
        Assert.Contains($"reports to {Address}", await RunAsync(ExitCode.Success, "status"), StringComparison.Ordinal);
        Assert.Equal([Path.GetFileName(ConnectionFile)], _config.GetFiles().Select(file => file.Name));

        await RunAsync(ExitCode.Success, "leave", "--yes");
        Assert.Empty(_config.GetFiles());
        Assert.Contains($"deny {ServiceNames.Sensor}", _services.Changes);
        await RunAsync(ExitCode.NotFound, "leave", "--yes");
    }

    [Fact]
    public async Task After_a_revocation_the_machine_says_that_it_is_not_accepted()
    {
        _secret = await AddAsync("web-1");
        await RunAsync(ExitCode.Success, "join", Address, "--yes");
        await RevokeAsync("web-1");

        var json = JsonDocument.Parse(await RunAsync(ExitCode.ServiceUnavailable, "status", "--json")).RootElement;

        Assert.Equal("unreachable", json.GetProperty("server").GetProperty("state").GetString());
        Assert.Equal(Address, json.GetProperty("server").GetProperty("address").GetString());
    }

    [Fact]
    public async Task A_used_code_changes_nothing_on_the_machine()
    {
        _secret = await AddAsync("web-1");
        await RunAsync(ExitCode.Success, "join", Address, "--yes");
        File.Delete(ConnectionFile);
        _services.Changes.Clear();
        await AddAsync("web-2");

        await RunAsync(ExitCode.PermissionDenied, "join", Address, "--yes");

        Assert.Empty(_config.GetFiles());
        Assert.Empty(_services.Changes);
    }

    [Theory]
    [InlineData("not a server", "")]
    [InlineData("127.0.0.1", "not a code")]
    public async Task Refuses_what_cannot_be_right(string address, string code)
    {
        _secret = code;

        await RunAsync(ExitCode.InvalidValue, "join", address, "--yes");

        Assert.Empty(_config.GetFiles());
    }

    [Fact]
    public async Task A_machine_does_not_join_twice()
    {
        _secret = await AddAsync("web-1");
        await RunAsync(ExitCode.Success, "join", Address, "--yes");
        await RunAsync(ExitCode.InvalidValue, "join", Address, "--yes");
    }

    [Fact]
    public async Task The_server_lists_and_revokes_machines()
    {
        Assert.Contains("No other machine", await RunOnServerAsync(ExitCode.Success, "sensors", "list"), StringComparison.Ordinal);
        using var web = await RemoteMachine.JoinAsync(_server, "web-1");

        Assert.Contains("web-1", await RunOnServerAsync(ExitCode.Success, "sensors", "list"), StringComparison.Ordinal);
        Assert.Contains("web-1", await RunOnServerAsync(ExitCode.Success, "status"), StringComparison.Ordinal);
        await RunOnServerAsync(ExitCode.InvalidValue, "sensors", "add", "web-1");
        await RunOnServerAsync(ExitCode.InvalidValue, "sensors", "add", "web 1");
        await RunOnServerAsync(ExitCode.NotFound, "sensors", "revoke", "web-2", "--yes");
        await RevokeAsync("web-1");
        Assert.Empty(_server.GetService<SensorDirectory>().Joined);
    }

    // Whoever can read it can send events in the name of the machine.
    [Fact(SkipUnless = nameof(IsLinux), Skip = "Linux only")]
    [UnsupportedOSPlatform("windows")]
    public void Only_the_owner_can_read_the_connection_on_linux()
    {
        SensorFile();

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(ConnectionFile));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Windows only")]
    [SupportedOSPlatform("windows")]
    public void Only_administrators_can_read_the_connection_on_windows()
    {
        SensorFile();
        var security = new FileInfo(ConnectionFile).GetAccessControl();
        var accounts = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => (SecurityIdentifier)rule.IdentityReference);

        Assert.True(security.AreAccessRulesProtected);
        Assert.Equal(TrustedAccounts.Get().OrderBy(sid => sid.Value), accounts.OrderBy(sid => sid.Value));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("nonsense")]
    [InlineData("""{ "Server": "10.0.0.5:8471", "ServerFingerprint": "00", "Identity": "nonsense" }""")]
    public void A_damaged_connection_is_not_mistaken_for_none(string content)
    {
        File.WriteAllText(ConnectionFile, content);

        Assert.Throws<InvalidDataException>(() => ServerConnection.Load(ConnectionFile));
    }

    private void SensorFile()
    {
        using var file = ServerConnection.CreateFile(ConnectionFile);
    }

    private async Task<string> AddAsync(string name) =>
        (await RunOnServerAsync(ExitCode.Success, "sensors", "add", name)).Trim().Split('\n')[^1].Trim();

    private Task<string> RevokeAsync(string name) =>
        RunOnServerAsync(ExitCode.Success, "sensors", "revoke", name, "--yes");

    private Task<string> RunOnServerAsync(int expected, params string[] args) =>
        RunAsync(expected, Path.Combine(_config.FullName, "none"), args);

    private Task<string> RunAsync(int expected, params string[] args) => RunAsync(expected, ConnectionFile, args);

    private async Task<string> RunAsync(int expected, string connectionFile, string[] args)
    {
        _output.GetStringBuilder().Clear();
        var machine = LocalMachine.Current with
        {
            ReadSecret = _ => _secret,
            ReadLine = _ => null,
            Services = _services,
            ConnectionFile = connectionFile,
        };

        var actual = await CommandLine.RunAsync(args, _test.Endpoint, _output, _error, Token, machine);

        Assert.True(expected == actual, $"{string.Join(' ', args)} ended with {actual}. {_error}");
        return _output.ToString();
    }

    private sealed class FakeServices : IServiceControl
    {
        public List<string> Changes { get; } = [];

        public bool IsRunning(string service) => true;

        public void Start(string service) => Changes.Add($"start {service}");

        public void Stop(string service) => Changes.Add($"stop {service}");

        public void AllowConnection(string service, string host) => Changes.Add($"allow {service} {host}");

        public void DenyConnections(string service) => Changes.Add($"deny {service}");

        public void AllowBlocking(string service) => Changes.Add($"allow blocking {service}");

        public void DenyBlocking(string service) => Changes.Add($"deny blocking {service}");
    }
}
