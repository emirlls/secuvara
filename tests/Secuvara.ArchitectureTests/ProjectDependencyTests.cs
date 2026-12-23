namespace Secuvara.ArchitectureTests;

public sealed class ProjectDependencyTests
{
    private static readonly Dictionary<string, string[]> s_allowedReferences = new()
    {
        ["Secuvara.Domain"] = [],
        ["Secuvara.Application"] = ["Secuvara.Domain"],
        ["Secuvara.Infrastructure"] = ["Secuvara.Application", "Secuvara.Domain"],
        ["Secuvara.Server"] = ["Secuvara.Application", "Secuvara.Infrastructure", "Secuvara.Contracts"],
        ["Secuvara.Contracts"] = [],
        ["Secuvara.Sensor"] = ["Secuvara.Contracts"],
        ["Secuvara.Sensor.Windows"] = ["Secuvara.Sensor", "Secuvara.Contracts"],
        ["Secuvara.Sensor.Linux"] = ["Secuvara.Sensor", "Secuvara.Contracts"],
        ["Secuvara.Cli"] = ["Secuvara.Contracts"],
    };

    [Fact]
    public void Projects_only_reference_the_projects_their_layer_allows()
    {
        var violations =
            from project in SourceProjects.Load().Values
            from reference in project.ProjectReferences
            where !s_allowedReferences.GetValueOrDefault(project.Name, []).Contains(reference)
            select $"{project.Name} -> {reference}";

        Assert.Empty(violations);
    }

    [Fact]
    public void Every_source_project_has_a_dependency_rule()
    {
        var projects = SourceProjects.Load().Keys;

        Assert.NotEmpty(projects);
        Assert.Empty(projects.Except(s_allowedReferences.Keys));
    }

    [Fact]
    public void Domain_depends_only_on_the_base_class_library()
    {
        var domain = SourceProjects.Load()["Secuvara.Domain"];

        Assert.Empty(domain.PackageReferences);
        Assert.Empty(domain.FrameworkReferences);
    }

    [Fact]
    public void Application_does_not_depend_on_the_web_framework()
    {
        var application = SourceProjects.Load()["Secuvara.Application"];

        Assert.Empty(application.FrameworkReferences);
        Assert.DoesNotContain(
            application.PackageReferences,
            package => package.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }
}
