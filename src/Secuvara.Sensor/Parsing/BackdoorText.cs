using System.Security.Cryptography;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Parsing;

/// <summary>Finds lines that let somebody come back to a Linux machine.</summary>
internal static class BackdoorText
{
    private static readonly string[] s_keyTypes = ["ssh-", "ecdsa-", "sk-ssh-", "sk-ecdsa-"];

    /// <summary>
    /// Finds a key in authorized_keys. Shown is its fingerprint, as "ssh-keygen -l" prints it. A new
    /// comment does not make it another key.
    /// </summary>
    public static RemarkableLine? OfAuthorizedKeys(string line)
    {
        if (line.StartsWith('#'))
        {
            return null;
        }

        // Options may come first and contain spaces: command="/bin/x y",no-pty ssh-ed25519 AAAA... anna@laptop
        var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        for (var i = 0; i + 1 < words.Length; i++)
        {
            if (s_keyTypes.Any(type => words[i].StartsWith(type, StringComparison.Ordinal))
                && FindFingerprint(words[i + 1]) is { } fingerprint)
            {
                var options = string.Join(' ', words[..i]);
                var comment = string.Join(' ', words[(i + 2)..]);
                return new RemarkableLine(
                    fingerprint, string.Join(' ', new[] { words[i], fingerprint, comment, options }.Where(part => part.Length > 0)));
            }
        }

        return null;
    }

    /// <summary>Finds commands that attackers typically hide in files like .bashrc, which people change often.</summary>
    public static RemarkableLine? OfShell(string line) =>
        OfScript(line) is { } command && ExecutionIndicators.InShellStartup(line) is not null ? command : null;

    /// <summary>Finds every command in a file that usually contains none.</summary>
    public static RemarkableLine? OfScript(string line) =>
        line.StartsWith('#') || line is "exit 0" ? null : new RemarkableLine(line, line);

    /// <summary>
    /// Finds every command, but does not show it. The file belongs to a user, who could replace it with a
    /// link to one that only the sensor may read.
    /// </summary>
    public static RemarkableLine? OfForeignScript(string line) =>
        OfScript(line) is { } command ? command with { Text = "a new command" } : null;

    private static string? FindFingerprint(string key)
    {
        var buffer = new byte[key.Length];
        return Convert.TryFromBase64String(key, buffer, out var length) && length > 0
            ? $"SHA256:{Convert.ToBase64String(SHA256.HashData(buffer.AsSpan(0, length))).TrimEnd('=')}"
            : null;
    }
}
