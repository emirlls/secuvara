namespace Secuvara.Application.Detection;

public interface IRetentionStore
{
    /// <summary>Deletes old events that no alert refers to and returns how many there were.</summary>
    Task<int> DeleteUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Deletes some of the oldest events that no alert refers to and returns how many there were.</summary>
    Task<int> DeleteOldestUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Returns how much space the data needs, without what was freed and will be used again.</summary>
    Task<long> GetUsedBytesAsync(CancellationToken cancellationToken);

    /// <summary>Deletes incidents that have been quiet since, with their alerts, evidence and notes.</summary>
    Task<int> DeleteIncidentsAsync(DateTimeOffset before, CancellationToken cancellationToken);

    /// <summary>Deletes mails that were sent or given up.</summary>
    Task<int> DeleteMailsAsync(DateTimeOffset before, CancellationToken cancellationToken);

    Task<int> DeleteAuditEntriesAsync(DateTimeOffset before, CancellationToken cancellationToken);
}
