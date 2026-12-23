using System.Reflection;
using System.Xml.Linq;

namespace Secuvara.ArchitectureTests;

/// <summary>Reads the declared dependencies of every project under <c>src</c>.</summary>
internal static class SourceProjects
{
    private static readonly string s_sourceDirectory = Path.Combine(FindRepositoryRoot(), "src");

    public static IReadOnlyDictionary<string, SourceProject> Load() =>
        Directory
            .EnumerateFiles(s_sourceDirectory, "*.csproj", SearchOption.AllDirectories)
            .Select(Parse)
            .ToDictionary(project => project.Name);

    private static SourceProject Parse(string path)
    {
        var document = XDocument.Load(path);

        return new SourceProject(
            Path.GetFileNameWithoutExtension(path),
            [.. Includes(document, "ProjectReference").Select(ProjectName)],
            [.. Includes(document, "PackageReference")],
            [.. Includes(document, "FrameworkReference")]);
    }

    private static IEnumerable<string> Includes(XDocument document, string itemName) =>
        document.Descendants(itemName).Select(item => item.Attribute("Include")?.Value).OfType<string>();

    // Project files may use either separator, and Path only understands the current platform's.
    private static string ProjectName(string include) =>
        Path.GetFileNameWithoutExtension(include.Replace('\\', '/'));

    private static string FindRepositoryRoot() =>
        typeof(SourceProjects).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "RepositoryRoot")
            .Value!;
}

internal sealed record SourceProject(
    string Name,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PackageReferences,
    IReadOnlyList<string> FrameworkReferences);
