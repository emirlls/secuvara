namespace Secuvara.Application.Reports;

/// <summary>Says whether this server watches something real. Nobody should mistake the demo for it.</summary>
public sealed record Edition(bool IsDemo)
{
    private const string Mark = "DEMO";

    /// <summary>Marks the title of something that leaves the panel, such as a report.</summary>
    public string Label(string title) => IsDemo ? $"{Mark}: {title}" : title;

    /// <summary>Names a file, without its extension.</summary>
    public string NameFile(string name) => IsDemo ? $"secuvara-demo-{name}" : $"secuvara-{name}";
}
