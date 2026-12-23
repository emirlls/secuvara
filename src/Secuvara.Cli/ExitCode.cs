namespace Secuvara.Cli;

/// <summary>Exit codes are part of the public interface; scripts rely on them.</summary>
internal static class ExitCode
{
    public const int Success = 0;
    public const int InvalidUsage = 2;
    public const int PermissionDenied = 3;
    public const int ServiceUnavailable = 4;
}
