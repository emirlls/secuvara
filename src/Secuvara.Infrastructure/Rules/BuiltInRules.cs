using System.Reflection;
using Secuvara.Application.Detection;
using Secuvara.Domain.Detection;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Secuvara.Infrastructure.Rules;

/// <summary>The rules that ship with Secuvara. They are part of the program, so nobody can edit them on disk.</summary>
internal static class BuiltInRules
{
    private static readonly Assembly s_assembly = typeof(BuiltInRules).Assembly;

    public static RuleCatalog LoadCatalog() => new(Load(), LoadTexts());

    public static IReadOnlyList<DetectionRule> Load() =>
        [.. Resources("rules/").Select(resource => RuleParser.Parse(resource.Content))];

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, RuleText>> LoadTexts()
    {
        var deserializer = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).Build();

        return Resources("texts/").ToDictionary(
            resource => resource.Name,
            resource => (IReadOnlyDictionary<string, RuleText>)deserializer
                .Deserialize<Dictionary<string, TextFile>>(resource.Content)
                .ToDictionary(pair => pair.Key, pair => pair.Value.ToText()));
    }

    private static IEnumerable<(string Name, string Content)> Resources(string folder)
    {
        foreach (var path in s_assembly.GetManifestResourceNames().Where(name => name.StartsWith(folder, StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(s_assembly.GetManifestResourceStream(path)!);
            yield return (Path.GetFileNameWithoutExtension(path), reader.ReadToEnd());
        }
    }

    private sealed class TextFile
    {
        public string Title { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        public List<string> Advice { get; set; } = [];

        public RuleText ToText() => new(Title, Description, Advice);
    }
}
