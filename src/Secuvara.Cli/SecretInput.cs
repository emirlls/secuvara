using System.Text;

namespace Secuvara.Cli;

/// <summary>
/// Reads a password without showing it. It is never an argument, because other users can see the
/// arguments of a program and shells keep them in their history.
/// </summary>
internal static class SecretInput
{
    /// <summary>Returns the first line of a pipe, or what somebody types.</summary>
    public static string Read(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return Console.In.ReadLine() ?? string.Empty;
        }

        Console.Error.Write(prompt);
        var typed = new StringBuilder();

        while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                typed.Length = Math.Max(0, typed.Length - 1);
            }
            else if (key.KeyChar != '\0')
            {
                typed.Append(key.KeyChar);
            }
        }

        Console.Error.WriteLine();
        return typed.ToString();
    }
}
