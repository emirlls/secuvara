namespace Secuvara.Cli;

/// <summary>Exit codes are part of the public interface; scripts rely on them.</summary>
internal static class ExitCode
{
    public const int Success = 0;
    public const int ServerError = 1;
    public const int InvalidUsage = 2;
    public const int PermissionDenied = 3;
    public const int ServiceUnavailable = 4;
    public const int InvalidValue = 5;
    public const int NotFound = 6;
    public const int MailNotSent = 7;
    public const int Canceled = 8;
    public const int SelfTestFailed = 9;
    public const int ProblemsFound = 10;
}
