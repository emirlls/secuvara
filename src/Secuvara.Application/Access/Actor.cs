namespace Secuvara.Application.Access;

/// <summary>Who does something, for the audit log.</summary>
public sealed record Actor(string Name)
{
    public static Actor Anonymous { get; } = new("-");

    /// <summary>An administrator of the machine who uses the command line.</summary>
    public static Actor FromCommandLine(string systemUser) => new($"cli:{systemUser}");
}
