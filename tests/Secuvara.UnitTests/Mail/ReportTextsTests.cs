using System.Reflection;
using System.Text.RegularExpressions;
using Secuvara.Application.Reports;
using Secuvara.Application.Settings;

namespace Secuvara.UnitTests.Mail;

public sealed partial class ReportTextsTests
{
    // The compiler already makes sure that every text exists.
    [Fact]
    public void Texts_use_the_same_values_in_every_language()
    {
        var english = ReportTexts.In("en");
        var texts = typeof(ReportTexts).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.PropertyType == typeof(string))
            .ToList();
        Assert.NotEmpty(texts);

        foreach (var translated in SettingDefinition.Languages.Select(ReportTexts.In))
        {
            Assert.All(texts, text => Assert.Equal(Placeholders(text, english), Placeholders(text, translated)));
            Assert.Equal(english.Severities.Keys, translated.Severities.Keys);
            Assert.Equal(english.Statuses.Keys, translated.Statuses.Keys);
            Assert.Equal(english.Outcomes.Keys, translated.Outcomes.Keys);
            Assert.Equal(english.BlindSources.Keys, translated.BlindSources.Keys);
            Assert.Equal(english.AttackKinds.Keys, translated.AttackKinds.Keys);
            Assert.Equal(english.ActionOutcomes.Keys, translated.ActionOutcomes.Keys);
            Assert.Equal(english.MissReasons.Keys, translated.MissReasons.Keys);
        }
    }

    private static IEnumerable<string> Placeholders(PropertyInfo text, ReportTexts texts)
    {
        var value = Assert.IsType<string>(text.GetValue(texts));
        Assert.NotEmpty(value);
        return Placeholder().Matches(value).Select(match => match.Value).Order();
    }

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Placeholder();
}
