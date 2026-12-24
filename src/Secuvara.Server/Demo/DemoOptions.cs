using System.Globalization;

namespace Secuvara.Server.Demo;

/// <summary>What the arguments of the program say about the demo.</summary>
/// <param name="Port">Where its panel listens. Not the usual port, so that both can run.</param>
internal sealed record DemoOptions(int Port)
{
    public const string Argument = "--demo";
    public const string Usage = "Usage: secuvara-server --demo [port]";

    private const int DefaultPort = 8480;

    /// <summary>Whether somebody asked for the demo, even if the rest makes no sense.</summary>
    public static bool IsWanted(string[] args) => args.Contains(Argument);

    /// <summary>Returns null when the arguments make no sense.</summary>
    public static DemoOptions? Parse(string[] args) => args switch
    {
        [Argument] => new DemoOptions(DefaultPort),
        [Argument, var text] when ushort.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port > 0 => new DemoOptions(port),
        _ => null,
    };
}
