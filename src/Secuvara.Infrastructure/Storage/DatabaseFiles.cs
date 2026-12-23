namespace Secuvara.Infrastructure.Storage;

/// <summary>The files in the data directory that belong to the database.</summary>
internal sealed record DatabaseFiles(string Directory)
{
    private const string TemporaryPrefix = "backup-";
    private const string TemporarySuffix = ".tmp";

    public string Database => Path.Combine(Directory, "secuvara.db");

    /// <summary>A backup that somebody wants to have restored.</summary>
    public string PendingRestore => Path.Combine(Directory, "restore.db");

    public string RefusedRestore => Path.Combine(Directory, "restore.refused");

    /// <summary>Copies that are made automatically, before something could go wrong.</summary>
    public string Backups => Path.Combine(Directory, "backups");

    public string CreateTemporaryName() => Path.Combine(Directory, $"{TemporaryPrefix}{Guid.NewGuid():N}{TemporarySuffix}");

    /// <summary>What a crash left behind.</summary>
    public IEnumerable<string> FindTemporary() =>
        System.IO.Directory.EnumerateFiles(Directory, $"{TemporaryPrefix}*{TemporarySuffix}");
}
