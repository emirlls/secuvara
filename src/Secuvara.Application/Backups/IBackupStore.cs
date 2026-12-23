namespace Secuvara.Application.Backups;

public interface IBackupStore
{
    /// <summary>
    /// Copies everything that is stored, as it is at one moment. The copy disappears when the
    /// stream is closed. The keys for encrypted values are not part of it.
    /// </summary>
    Task<Stream> CreateAsync(CancellationToken cancellationToken);
}
