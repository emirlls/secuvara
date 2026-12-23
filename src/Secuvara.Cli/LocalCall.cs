using System.CommandLine;
using Secuvara.Cli.Resources;
using Secuvara.Cli.Services;

namespace Secuvara.Cli;

/// <summary>Does something on this machine and turns failures into a message and an exit code.</summary>
internal static class LocalCall
{
    public static async Task<int> RunAsync(ParseResult result, Func<Task<int>> action)
    {
        var error = result.InvocationConfiguration.Error;

        try
        {
            return await action();
        }
        catch (RefusedException exception)
        {
            await error.WriteLineAsync(exception.Message);
            return exception.ExitCode;
        }
        catch (ServiceControlException exception)
        {
            await error.WriteLineAsync(Text.ServiceFailed(exception.Service));
            return ExitCode.ServerError;
        }
        catch (UnauthorizedAccessException)
        {
            await error.WriteLineAsync(Text.PermissionDenied);
            return ExitCode.PermissionDenied;
        }
        catch (IOException exception)
        {
            await error.WriteLineAsync(exception.Message);
            return ExitCode.ServerError;
        }
    }
}
