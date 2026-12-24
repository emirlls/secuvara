using System.Globalization;
using System.Text;

namespace Secuvara.Sensor.Parsing;

/// <summary>
/// Finds command lines that a web server started in the log of the Linux audit system. Two lines
/// describe one start: who started which program, and with which arguments.
/// </summary>
/// <param name="findUser">Finds the name for the number of an account.</param>
internal sealed class AuditLogParser(Func<string, string?> findUser) : ILogLineParser
{
    /// <summary>The name of the rule that an administrator adds to the audit system.</summary>
    public const string Key = "secuvara-web";

    /// <summary>Services have no login. Whoever logged in, and also cron, does.</summary>
    private const string NoLogin = "4294967295";

    private const int MaxPending = 100;

    private static readonly HashSet<string> s_shells =
        ["sh", "dash", "bash", "zsh", "ksh", "ash", "busybox", "nc", "ncat", "nc.openbsd", "nc.traditional", "socat"];

    // Programs attackers run to fetch or decode a payload. They are watched for how they are used.
    private static readonly HashSet<string> s_tools =
        ["curl", "wget", "base64", "python", "python3", "perl", "ruby", "mkfifo", "chmod"];

    private readonly Dictionary<string, Start> _pending = [];

    public bool NeedsHeader => false;

    public bool ReadHeader(string line) => false;

    public bool IsIrrelevant(string line) =>
        line.StartsWith("type=", StringComparison.Ordinal) || line.StartsWith("node=", StringComparison.Ordinal);

    public CollectedEvent? Parse(string line, string sourceRef)
    {
        var fields = ReadFields(line);

        if (!fields.TryGetValue("msg", out var id))
        {
            return null;
        }

        switch (fields.GetValueOrDefault("type"))
        {
            case "SYSCALL" when IsAudited(fields):
                if (_pending.Count >= MaxPending)
                {
                    _pending.Clear();
                }

                _pending[id] = new Start(fields["uid"], fields["exe"].Trim('"'));
                return null;
            case "EXECVE" when _pending.Remove(id, out var start):
                return ToEvent(start, id, ReadArguments(fields), sourceRef);
            default:
                return null;
        }
    }

    private static bool IsAudited(Dictionary<string, string> fields) =>
        fields.GetValueOrDefault("key") == $"\"{Key}\""
        && fields.GetValueOrDefault("success") == "yes"
        && fields.GetValueOrDefault("auid") is NoLogin or "-1" or "unset"
        && fields.ContainsKey("uid")
        && fields.TryGetValue("exe", out var program)
        && IsWatched(program.Trim('"'));

    private static bool IsWatched(string program) =>
        s_shells.Contains(Name(program)) || s_tools.Contains(Name(program));

    private static string Name(string program) => program.Split('/')[^1];

    private CollectedEvent? ToEvent(Start start, string id, IReadOnlyList<string> arguments, string sourceRef)
    {
        var command = string.Join(' ', arguments);
        var indicator = ExecutionIndicators.InShellCommand(command);

        if (indicator is null)
        {
            // Websites send mail this way all day.
            if (arguments is [_, "-c", var only]
                && only.Split(' ')[0].EndsWith("/sendmail", StringComparison.Ordinal)
                && only.IndexOfAny([';', '|', '&', '`', '$', '\n', '<', '>', '(']) < 0)
            {
                return null;
            }

            // A tool the web server ran without doing anything unusual is left alone.
            if (!s_shells.Contains(Name(start.Program)))
            {
                return null;
            }
        }

        // audit(1767268800.123:456):
        var time = id["audit(".Length..id.IndexOf(':', StringComparison.Ordinal)].Split('.');
        var milliseconds = (long.Parse(time[0], CultureInfo.InvariantCulture) * 1000)
            + int.Parse(time[1], CultureInfo.InvariantCulture);
        var user = findUser(start.UserId) ?? start.UserId;

        return new CollectedEvent(
            indicator is null ? CollectedEventTypes.WebServerShell : CollectedEventTypes.SuspiciousCommand,
            DateTimeOffset.FromUnixTimeMilliseconds(milliseconds),
            sourceRef,
            SourceIp: null,
            user,
            indicator is null
                ? $"{start.Program} started by {user}: {CommandText.Mask(command)}"
                : $"Pattern={indicator} {start.Program} by {user}: {CommandText.Mask(command)}")
        {
            Target = start.Program,
        };
    }

    private static Dictionary<string, string> ReadFields(string line)
    {
        Dictionary<string, string> fields = [];

        // What follows this character repeats the fields in a form for people.
        foreach (var part in line.Split('\u001d')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Split('=', 2) is [var name, var value])
            {
                fields.TryAdd(name, value);
            }
        }

        return fields;
    }

    private static List<string> ReadArguments(Dictionary<string, string> fields)
    {
        List<string> arguments = [];

        while (fields.TryGetValue($"a{arguments.Count}", out var value))
        {
            arguments.Add(Decode(value));
        }

        return arguments;
    }

    // Unusual text is written as hexadecimal digits without quotes.
    private static string Decode(string value) =>
        value.StartsWith('"') ? value.Trim('"')
        : value.Length % 2 == 0 && value.All(char.IsAsciiHexDigit) ? Encoding.UTF8.GetString(Convert.FromHexString(value))
        : value;

    private sealed record Start(string UserId, string Program);
}
