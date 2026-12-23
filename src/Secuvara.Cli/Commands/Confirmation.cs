using System.CommandLine;
using Secuvara.Cli.Resources;

namespace Secuvara.Cli.Commands;

/// <summary>Asks before something that cannot be undone. Nobody there to answer means no.</summary>
internal static class Confirmation
{
    public static Option<bool> CreateOption() => new("--yes") { Description = Text.YesDescription };

    /// <exception cref="RefusedException">Somebody changed their mind.</exception>
    public static async Task RequireAsync(ParseResult result, Option<bool> yes, LocalMachine machine, string consequence)
    {
        if (result.GetValue(yes))
        {
            return;
        }

        await result.InvocationConfiguration.Error.WriteLineAsync(consequence);

        // The English word always works, because the language may not be the one people expect.
        if (machine.ReadLine(Text.ConfirmPrompt(Text.ConfirmWord))?.Trim() is not { } answer
            || (answer != Text.ConfirmWord && answer != "yes"))
        {
            throw new RefusedException(ExitCode.Canceled, Text.Canceled);
        }
    }
}
