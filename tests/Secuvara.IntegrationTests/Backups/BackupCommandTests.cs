using System.Globalization;
using Microsoft.Data.Sqlite;
using Secuvara.Application.Audit;
using Secuvara.Application.Settings;
using Secuvara.Cli;
using Secuvara.Contracts;

namespace Secuvara.IntegrationTests.Backups;

public sealed class BackupCommandTests : IAsyncLifetime
{
    private const string Password = "correct horse battery staple";

    private readonly TestEndpoint _test = new();
    private readonly InstalledServer _services;
    private readonly DirectoryInfo _files = Directory.CreateTempSubdirectory("scv-");
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();
    private string? _answer;

    public BackupCommandTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
        _services = new InstalledServer(_test);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Backup => Path.Combine(_files.FullName, "backup.db");

    private string Database => Path.Combine(_test.DataDirectory, "secuvara.db");

    public ValueTask InitializeAsync()
    {
        _services.Start(ServiceNames.Server);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _output.DisposeAsync();
        await _error.DisposeAsync();
        _files.Delete(recursive: true);
        _test.Dispose();
    }

    [Fact]
    public async Task A_restored_backup_brings_back_what_was_changed_since()
    {
        await RunAsync(ExitCode.Success, "config", "set", "retention.incidents", "90");
        await RunAsync(ExitCode.Success, "backup", "create", Backup);
        await RunAsync(ExitCode.Success, "config", "set", "retention.incidents", "30");

        await RunAsync(ExitCode.Success, "backup", "restore", Backup, "--yes");

        Assert.Equal(90, (await _services.Server.GetService<ISettingsStore>().GetAsync(Token)).Values.IncidentRetentionDays);
        Assert.False(File.Exists(Path.Combine(_test.DataDirectory, DataDirectory.PendingRestore)));
        Assert.Single(Directory.GetFiles(Path.Combine(_test.DataDirectory, "backups"), "*-before-restore.db"));
        Assert.Equal("wal", await QueryAsync(Database, "PRAGMA journal_mode"));
        Assert.Equal(
            [AuditActions.BackupRestored, AuditActions.BackupCreated],
            (await _services.Server.GetService<IAuditLog>().ListAsync(null, 2, Token)).Select(entry => entry.Action));
    }

    [Fact]
    public async Task A_damaged_database_can_be_replaced()
    {
        await RunAsync(ExitCode.Success, "backup", "create", Backup);
        _services.Stop(ServiceNames.Server);
        await File.WriteAllTextAsync(Database, "not a database", Token);

        await RunAsync(ExitCode.Success, "backup", "restore", Backup, "--yes");

        await RunAsync(ExitCode.Success, "status");
    }

    [Theory]
    [InlineData("UPDATE __EFMigrationsHistory SET MigrationId = '99990101000000_Future' WHERE MigrationId LIKE '%_Mail'")]
    [InlineData("DROP TABLE __EFMigrationsHistory")]
    public async Task A_backup_that_does_not_fit_changes_nothing(string damage)
    {
        await RunAsync(ExitCode.Success, "backup", "create", Backup);
        await RunAsync(ExitCode.Success, "config", "set", "retention.incidents", "30");
        await QueryAsync(Backup, damage);

        await RunAsync(ExitCode.InvalidValue, "backup", "restore", Backup, "--yes");

        Assert.Equal(30, (await _services.Server.GetService<ISettingsStore>().GetAsync(Token)).Values.IncidentRetentionDays);
        Assert.Empty(Directory.GetFiles(_test.DataDirectory, "restore.*"));
    }

    [Fact]
    public async Task A_file_that_is_no_database_changes_nothing()
    {
        await File.WriteAllTextAsync(Backup, "hello", Token);

        await RunAsync(ExitCode.InvalidValue, "backup", "restore", Backup, "--yes");

        await RunAsync(ExitCode.Success, "status");
    }

    [Fact]
    public async Task A_backup_does_not_contain_the_mail_password()
    {
        await RunAsync(ExitCode.Success, "config", "set", "smtp.host", "mail.example.com");
        await RunAsync(ExitCode.Success, "smtp", "set-password");

        await RunAsync(ExitCode.Success, "backup", "create", Backup);

        Assert.DoesNotContain(Password, await File.ReadAllTextAsync(Backup, Token), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_test.DataDirectory, "*.tmp"));
    }

    [Fact]
    public async Task An_existing_file_is_not_overwritten()
    {
        await File.WriteAllTextAsync(Backup, "important", Token);

        await RunAsync(ExitCode.InvalidValue, "backup", "create", Backup);

        Assert.Equal("important", await File.ReadAllTextAsync(Backup, Token));
    }

    [Fact]
    public async Task No_file_is_left_when_the_server_is_not_running()
    {
        _services.Stop(ServiceNames.Server);

        await RunAsync(ExitCode.ServiceUnavailable, "backup", "create", Backup);

        Assert.False(File.Exists(Backup));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no")]
    public async Task Without_a_yes_nothing_is_deleted_or_restored(string? answer)
    {
        await RunAsync(ExitCode.Success, "backup", "create", Backup);
        _services.Changes.Clear();
        _answer = answer;

        await RunAsync(ExitCode.Canceled, "data", "delete");
        await RunAsync(ExitCode.Canceled, "backup", "restore", Backup);

        Assert.Empty(_services.Changes);
        Assert.True(File.Exists(Database));
    }

    [Fact]
    public async Task Deleting_data_removes_only_what_secuvara_created()
    {
        var other = Path.Combine(_test.DataDirectory, "notes.txt");
        await File.WriteAllTextAsync(other, "mine", Token);
        _answer = "yes";

        await RunAsync(ExitCode.Success, "data", "delete");

        Assert.Equal([other], Directory.GetFileSystemEntries(_test.DataDirectory));
        Assert.Equal([$"stop {ServiceNames.Sensor}", $"stop {ServiceNames.Server}"], _services.Changes.TakeLast(2));
    }

    [Fact]
    public async Task Service_status_tells_which_one_is_down()
    {
        await RunAsync(ExitCode.ServiceUnavailable, "service", "status");

        Assert.Matches(@"Server\s+Running\s+Sensor\s+Stopped", _output.ToString());
    }

    private static async Task<string?> QueryAsync(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (await command.ExecuteScalarAsync(Token))?.ToString();
    }

    private async Task RunAsync(int expected, params string[] args)
    {
        var machine = LocalMachine.Current with
        {
            ReadSecret = _ => Password,
            ReadLine = _ => _answer,
            Services = _services,
            DataDirectory = _test.DataDirectory,
        };
        var actual = await CommandLine.RunAsync(args, _test.Endpoint, _output, _error, Token, machine);

        Assert.True(expected == actual, $"{string.Join(' ', args)}: {actual}\n{_error}");
    }
}
