namespace Secuvara.Infrastructure.Threats;

/// <summary>The copy of a threat list, apart from the list because it is large.</summary>
internal sealed class ThreatListContent
{
    public required string Name { get; init; }

    public required string Text { get; set; }
}
