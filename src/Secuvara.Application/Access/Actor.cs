namespace Secuvara.Application.Access;

/// <summary>Who does something, for the audit log.</summary>
public sealed record Actor(string Name)
{
    public static Actor Anonymous { get; } = new("-");

    /// <summary>Somebody with access to the machine, when it is not known who.</summary>
    public static Actor Machine { get; } = new("cli");

    /// <summary>An administrator of the machine who uses the command line.</summary>
    public static Actor FromCommandLine(string systemUser) => new($"cli:{systemUser}");
}
