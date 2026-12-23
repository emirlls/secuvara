using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Secuvara.Application.Access;
using Secuvara.Application.Audit;

namespace Secuvara.Infrastructure.Storage;

/// <summary>
/// Gets the database ready before anything uses it: restores a waiting backup, and upgrades the
/// tables after making a copy.
/// </summary>
internal sealed partial class DatabasePreparation(
    IDbContextFactory<SecuvaraDbContext> contextFactory,
    DatabaseFiles files,
    TimeProvider timeProvider,
    ILogger<DatabasePreparation> logger)
{
    private const int KeptBackups = 5;

    // SQLite keeps recent changes in a file of its own, which must stay with the database.
    private static readonly string[] s_suffixes = ["", "-wal", "-shm"];

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var leftover in files.FindTemporary())
        {
            File.Delete(leftover);
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var known = context.Database.GetMigrations().ToHashSet();
        var isRestored = await RestoreAsync(known, cancellationToken);

        await UpgradeAsync(context, known, cancellationToken);

        if (isRestored)
        {
            // A backup is a single file. This lets people read while something is written again.
            await context.Database.ExecuteSqlAsync($"PRAGMA journal_mode = WAL", cancellationToken);
            context.AuditEntries.Add(
                AuditEntry.Create(timeProvider.GetUtcNow(), Actor.Machine, AuditActions.BackupRestored));
            await context.SaveChangesAsync(cancellationToken);
            File.Delete(files.PendingRestore);
        }
    }

    private async Task UpgradeAsync(
        SecuvaraDbContext context, HashSet<string> known, CancellationToken cancellationToken)
    {
        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();

        if (!known.IsSupersetOf(applied))
        {
            throw new InvalidOperationException(
                "The database was used by a newer version of Secuvara. Install that version again, or restore a backup"
                + $" from '{files.Backups}'.");
        }

        if (applied.Count > 0 && applied.Count < known.Count)
        {
            var copy = CreateBackupName("before-upgrade");
            await context.CopyToAsync(copy, cancellationToken);
            LogUpgrading(copy);
        }

        await context.Database.MigrateAsync(cancellationToken);
    }

    /// <summary>
    /// Every step can be repeated after a crash, because the backup is only deleted at the end.
    /// The previous database is moved and not copied, so that a damaged one is no obstacle.
    /// </summary>
    private async Task<bool> RestoreAsync(HashSet<string> known, CancellationToken cancellationToken)
    {
        if (!File.Exists(files.PendingRestore))
        {
            return false;
        }

        if (!await IsUsableAsync(files.PendingRestore, known, cancellationToken))
        {
            File.Move(files.PendingRestore, files.RefusedRestore, overwrite: true);
            LogRefused();
            return false;
        }

        // The backup may belong to somebody else. A copy belongs to the server.
        var incoming = files.CreateTemporaryName();
        File.Copy(files.PendingRestore, incoming);

        var previous = CreateBackupName("before-restore");

        foreach (var suffix in s_suffixes.Where(suffix => File.Exists(files.Database + suffix)))
        {
            File.Move(files.Database + suffix, previous + suffix);
        }

        File.Move(incoming, files.Database);
        LogRestored(previous);
        return true;
    }

    private static async Task<bool> IsUsableAsync(string path, HashSet<string> known, CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ConnectionString;

        try
        {
            await using var connection = new SqliteConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();

            command.CommandText = "PRAGMA integrity_check";

            if (await command.ExecuteScalarAsync(cancellationToken) is not "ok")
            {
                return false;
            }

            command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var applied = new List<string>();

            while (await reader.ReadAsync(cancellationToken))
            {
                applied.Add(reader.GetString(0));
            }

            return applied.Count > 0 && known.IsSupersetOf(applied);
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    private string CreateBackupName(string reason)
    {
        Directory.CreateDirectory(files.Backups);

        var old = Directory.EnumerateFiles(files.Backups, "*.db")
            .OrderDescending(StringComparer.Ordinal)
            .Skip(KeptBackups - 1);

        foreach (var file in old.SelectMany(path => s_suffixes.Select(suffix => path + suffix)).ToList())
        {
            File.Delete(file);
        }

        // The name starts with the time, so that the newest one comes last.
        var time = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmssfff", CultureInfo.InvariantCulture);
        return Path.Combine(files.Backups, $"{time}-{reason}.db");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Upgrading the database. A copy was saved as '{Copy}'.")]
    private partial void LogUpgrading(string copy);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A backup was restored. The previous database is now '{Previous}'.")]
    private partial void LogRestored(string previous);

    [LoggerMessage(Level = LogLevel.Error, Message =
        "The backup was not restored. It is damaged, not from Secuvara or from a newer version. Nothing was changed.")]
    private partial void LogRefused();
}
