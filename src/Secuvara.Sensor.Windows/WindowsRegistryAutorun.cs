using System.Security;
using Microsoft.Win32;
using Secuvara.Sensor.Sources;

namespace Secuvara.Sensor.Windows;

/// <summary>
/// Reads the registry keys that start a program at every logon. The machine key and the key of every
/// user that is logged in are read. Windows writes persistence here, and so do many normal programs.
/// </summary>
internal static class WindowsRegistryAutorun
{
    private static readonly string[] s_subPaths =
    [
        @"Software\Microsoft\Windows\CurrentVersion\Run",
        @"Software\Microsoft\Windows\CurrentVersion\RunOnce",
    ];

    public static IReadOnlyList<AutorunEntry> Read()
    {
        List<AutorunEntry> entries = [];
        ReadFrom(entries, Registry.LocalMachine, "HKLM", owner: null);

        foreach (var sid in UserHives())
        {
            using var hive = TryOpen(Registry.Users, sid);
            if (hive is not null)
            {
                ReadFrom(entries, hive, $@"HKU\{sid}", WindowsAccounts.FindName(sid) ?? sid);
            }
        }

        return entries;
    }

    // Only the hives of people, not .DEFAULT or the matching _Classes hives.
    private static IEnumerable<string> UserHives()
    {
        try
        {
            return Registry.Users.GetSubKeyNames().Where(name =>
                name.StartsWith("S-1-5-21-", StringComparison.Ordinal)
                && !name.EndsWith("_Classes", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
        {
            return [];
        }
    }

    private static void ReadFrom(List<AutorunEntry> entries, RegistryKey root, string prefix, string? owner)
    {
        foreach (var subPath in s_subPaths)
        {
            using var key = TryOpen(root, subPath);
            if (key is null)
            {
                continue;
            }

            string[] names;
            try
            {
                names = key.GetValueNames();
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
            {
                continue;
            }

            foreach (var name in names.Where(name => name.Length > 0))
            {
                // The literal value, so that a command and its %variables% are visible as they stand.
                var command = key.GetValue(name, string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString();
                entries.Add(new AutorunEntry($@"{prefix}\{subPath}", name, command ?? string.Empty, owner));
            }
        }
    }

    private static RegistryKey? TryOpen(RegistryKey root, string subKey)
    {
        try
        {
            return root.OpenSubKey(subKey);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or SecurityException or IOException)
        {
            return null;
        }
    }
}
