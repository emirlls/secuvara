using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace Secuvara.Server.Demo;

/// <summary>Runs the demo until somebody stops it, and leaves nothing behind.</summary>
internal static class DemoProgram
{
    private const int InvalidArguments = 2;

    // Without letters and digits that look alike, because somebody has to type it.
    private const string PasswordCharacters = "abcdefghjkmnpqrstuvwxyz23456789";
    private const int PasswordLength = 16;

    public static async Task<int> RunAsync(string[] args)
    {
        if (DemoOptions.Parse(args) is not { } options)
        {
            await Console.Error.WriteLineAsync(DemoOptions.Usage);
            return InvalidArguments;
        }

        // Only the current user can open it.
        var directory = Directory.CreateTempSubdirectory("secuvara-demo-");

        try
        {
            await RunAsync(directory.FullName, options.Port);
            return 0;
        }
        catch (IOException exception)
        {
            await Console.Error.WriteLineAsync($"{exception.Message} {DemoOptions.Usage}");
            return 1;
        }
        finally
        {
            await DeleteAsync(directory);
        }
    }

    private static async Task RunAsync(string directory, int port)
    {
        var password = RandomNumberGenerator.GetString(PasswordCharacters, PasswordLength);
        await using var app = DemoHost.Create(directory, port, password);

        await app.StartAsync();
        await Console.Out.WriteLineAsync(
            $"""

            DEMO. Everything it shows is invented. Nothing on this machine is watched, and no mail is sent.

              Panel      http://127.0.0.1:{port}
              Accounts   demo (analyst), viewer, admin (needs an authenticator app, like a real administrator)
              Password   {password}

            Press Ctrl+C to stop. The data of the demo is deleted then.

            """);
        await app.WaitForShutdownAsync();
    }

    private static async Task DeleteAsync(DirectoryInfo directory)
    {
        // Otherwise, Windows does not let go of the database.
        SqliteConnection.ClearAllPools();

        try
        {
            directory.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await Console.Error.WriteLineAsync($"The data of the demo could not be deleted: {directory.FullName}");
        }
    }
}
