using Secuvara.Sensor.Blocking;

namespace Secuvara.Sensor.Windows;

/// <summary>
/// Keeps one rule in the Windows firewall, where administrators can see it. Unlike on Linux, the
/// rule does not end by itself, so the sensor changes it in time and removes it when it stops.
/// </summary>
internal sealed class WindowsAddressFirewall : IAddressFirewall
{
    public const string RuleName = "Secuvara: blocked addresses";

    private const int Inbound = 1;
    private const int Block = 0;
    private const int AllProfiles = int.MaxValue;

    /// <summary>A group policy ignores the rules of this machine.</summary>
    private const int Overridden = 1;

    private static readonly int[] s_profiles = [1, 2, 4];

    public Task ApplyAsync(IReadOnlyList<BlockedAddress> blocked, CancellationToken cancellationToken)
    {
        dynamic policy = Create("HNetCfg.FwPolicy2");
        CheckTurnedOn(policy);

        if (blocked.Count == 0)
        {
            policy.Rules.Remove(RuleName);
            return Task.CompletedTask;
        }

        var addresses = string.Join(',', blocked.Select(b => b.Address));

        if (FindRule(policy) is { } existing)
        {
            Fill(existing, addresses);
        }
        else
        {
            dynamic rule = Create("HNetCfg.FwRule");
            rule.Name = RuleName;
            Fill(rule, addresses);
            policy.Rules.Add(rule);
        }

        return Task.CompletedTask;
    }

    private static void CheckTurnedOn(dynamic policy)
    {
        int active = policy.CurrentProfileTypes;

        foreach (var profile in s_profiles.Where(profile => (active & profile) != 0))
        {
            if (!(bool)policy.FirewallEnabled[profile])
            {
                throw new NoFirewallException("The Windows firewall is turned off.");
            }
        }

        if ((int)policy.LocalPolicyModifyState == Overridden)
        {
            throw new NoFirewallException("A group policy ignores the rules of this machine.");
        }
    }

    // Somebody may have changed or turned off the rule.
    private static void Fill(dynamic rule, string addresses)
    {
        rule.Description = "Managed by Secuvara. See \"secuvara block list\".";
        rule.Direction = Inbound;
        rule.Action = Block;
        rule.Profiles = AllProfiles;
        rule.RemoteAddresses = addresses;
        rule.Enabled = true;
    }

    private static object? FindRule(dynamic policy)
    {
        try
        {
            return policy.Rules.Item(RuleName);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static object Create(string name) =>
        Activator.CreateInstance(Type.GetTypeFromProgID(name, throwOnError: true)!)!;
}
