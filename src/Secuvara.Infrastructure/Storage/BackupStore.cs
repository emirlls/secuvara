using Microsoft.EntityFrameworkCore;
using Secuvara.Application.Backups;

namespace Secuvara.Infrastructure.Storage;

internal sealed class BackupStore(IDbContextFactory<SecuvaraDbContext> contextFactory, DatabaseFiles files) : IBackupStore
{
    public async Task<Stream> CreateAsync(CancellationToken cancellationToken)
    {
        var path = files.CreateTemporaryName();

        try
        {
            await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
            await context.CopyToAsync(path, cancellationToken);

            return new FileStream(path, new FileStreamOptions
            {
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan | FileOptions.DeleteOnClose,
            });
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }
}

internal static class DatabaseCopy
{
    /// <summary>Writes a copy without blocking anybody who uses the database.</summary>
    public static Task CopyToAsync(this SecuvaraDbContext context, string path, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlAsync($"VACUUM INTO {path}", cancellationToken);
}
