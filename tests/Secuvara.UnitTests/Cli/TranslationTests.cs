using System.Collections;
using System.Globalization;
using System.Reflection;
using Secuvara.Cli.Resources;

namespace Secuvara.UnitTests.Cli;

public sealed class TranslationTests
{
    [Fact]
    public void Turkish_translates_every_english_text() =>
        Assert.Equal(Keys(CultureInfo.InvariantCulture), Keys(CultureInfo.GetCultureInfo("tr")));

    [Fact]
    public void Every_text_used_in_code_exists()
    {
        var used = typeof(Text)
            .GetProperties(BindingFlags.Static | BindingFlags.Public)
            .Where(property => property.PropertyType == typeof(string))
            .Select(property => property.Name);

        Assert.Equal(Keys(CultureInfo.InvariantCulture), used.Order(StringComparer.Ordinal));
    }

    private static IEnumerable<string> Keys(CultureInfo culture) =>
        Text.Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
            .Cast<DictionaryEntry>()
            .Select(entry => (string)entry.Key)
            .Order(StringComparer.Ordinal);
}
