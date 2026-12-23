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

    /// <summary>There is nothing to read on this machine, such as no web server.</summary>
    NotConfigured,

    /// <summary>The operating system could write this log, but an administrator has to turn it on.</summary>
    TurnedOff,
}
