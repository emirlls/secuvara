using System.CommandLine;
using Secuvara.Cli.Resources;

namespace Secuvara.Cli.Commands;

internal static class LanguageOption
{
    private const string Turkish = "tr";
    private const string English = "en";

    /// <summary>The language of the caller, if there are mails and reports in it.</summary>
    public static string Default => Caller.Language == Turkish ? Turkish : English;

    public static Option<string> Create()
    {
        var option = new Option<string>("--lang") { Description = Text.LanguageOptionDescription };
        option.AcceptOnlyFromAmong(English, Turkish);
        return option;
    }
}
