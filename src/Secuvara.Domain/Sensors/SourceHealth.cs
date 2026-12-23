namespace Secuvara.Domain.Sensors;

/// <summary>What the sensor says about one of its data sources.</summary>
public sealed record SourceHealth(string Name, SourceState State)
{
    public bool IsBlind => State is SourceState.PermissionDenied or SourceState.NotFound or SourceState.Failed;
}

public enum SourceState
{
    Starting,
    Working,
    PermissionDenied,
    NotFound,
    Failed,
}
