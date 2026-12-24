using System.CommandLine;
using System.CommandLine.Parsing;
using System.Globalization;
using Secuvara.Cli.Resources;

namespace Secuvara.Cli.Commands;

internal static class TimeOption
{
    /// <summary>Creates an option for a time. One without a zone is the time of this machine.</summary>
    public static Option<DateTimeOffset?> Create(string name, string description, bool isRequired) => new(name)
    {
        Description = description,
        Required = isRequired,
        CustomParser = Parse,
    };

    private static DateTimeOffset? Parse(ArgumentResult result)
    {
        var text = result.Tokens[0].Value;

        // Only the order year, month, day means the same to everybody.
        if (text.Length > 4 && text[4] == '-'
            && DateTimeOffset.TryParse(
                text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time))
        {
            return time;
        }

        result.AddError(Text.InvalidTime(text));
        return null;
    }
}
