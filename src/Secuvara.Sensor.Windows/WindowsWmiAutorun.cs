using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Secuvara.Contracts.Ipc.V1;
using Secuvara.Sensor.Parsing;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Windows;

/// <summary>
/// Reads the commands and scripts that Windows runs when something happens (permanent WMI
/// subscriptions). They leave no trace in the task scheduler, the services or the registry keys
/// that people look at. Consumers that only write a log or a mail are left out.
/// </summary>
internal static class WindowsWmiAutorun
{
    private const string CommandLine = "CommandLineEventConsumer";
    private const string Script = "ActiveScriptEventConsumer";

    // By default, subscriptions work in the first one. The second one is an old place that still works.
    private static readonly string[] s_namespaces = [@"root\subscription", @"root\default"];

    /// <exception cref="LogSourceException">Windows does not tell.</exception>
    public static IReadOnlyList<AutorunEntry> Read() => [.. s_namespaces.SelectMany(ReadFrom)];

    /// <summary>Returns null for consumers that run nothing.</summary>
    internal static AutorunEntry? ToEntry(string location, string type, Func<string, object?> find)
    {
        var command = type switch
        {
            CommandLine => $"{find("ExecutablePath")} {find("CommandLineTemplate")}".Trim(),
            Script => $"{find("ScriptingEngine")}: {find("ScriptText") ?? find("ScriptFileName")}",
            _ => null,
        };

        return command is null
            ? null
            : new AutorunEntry($@"{location}\{type}", find("Name") as string ?? "?", command, FindOwner(find("CreatorSID") as byte[]))
            {
                Type = CollectedEventTypes.WmiConsumerAdded,
                ReportsChanges = true,
            };
    }

    private static List<AutorunEntry> ReadFrom(string location)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(
                new ManagementScope(location),
                new ObjectQuery("SELECT * FROM __EventConsumer"),
                new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(30) });
            using var results = searcher.Get();
            List<AutorunEntry> entries = [];

            foreach (var consumer in results)
            {
                using (consumer)
                {
                    if (ToEntry(location, consumer.ClassPath.ClassName, name => Find(consumer, name)) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }
            }

            return entries;
        }
        catch (ManagementException exception) when (
            exception.ErrorCode is ManagementStatus.InvalidNamespace or ManagementStatus.InvalidClass)
        {
            return [];
        }
        catch (Exception exception) when (exception is ManagementException or COMException or UnauthorizedAccessException)
        {
            throw new LogSourceException(
                exception is UnauthorizedAccessException or ManagementException { ErrorCode: ManagementStatus.AccessDenied }
                    ? SourceState.PermissionDenied
                    : SourceState.Failed,
                "Windows does not tell which commands it runs by itself.",
                exception);
        }
    }

    private static object? Find(ManagementBaseObject consumer, string name)
    {
        try
        {
            return consumer[name];
        }
        catch (ManagementException exception) when (exception.ErrorCode == ManagementStatus.NotFound)
        {
            return null;
        }
    }

    private static string? FindOwner(byte[]? sid)
    {
        try
        {
            return sid is null ? null : WindowsAccounts.FindPerson(new SecurityIdentifier(sid, 0));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
