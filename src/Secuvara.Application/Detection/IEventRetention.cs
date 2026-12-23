namespace Secuvara.Application.Detection;

public interface IEventRetention
{
    /// <summary>Deletes old events that no alert refers to and returns how many there were.</summary>
    Task<int> DeleteUnusedEventsAsync(DateTimeOffset before, CancellationToken cancellationToken);
}
