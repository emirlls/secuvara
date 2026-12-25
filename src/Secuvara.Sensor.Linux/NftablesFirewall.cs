using System.ComponentModel;
using System.Diagnostics;
using Secuvara.Sensor.Blocking;

namespace Secuvara.Sensor.Linux;

/// <summary>Keeps a table of its own beside those of ufw, firewalld or Docker.</summary>
internal sealed class NftablesFirewall : IAddressFirewall
{
    // A full path, so that a manipulated PATH cannot make root run something else.
    private const string Nft = "/usr/sbin/nft";

    public async Task ApplyAsync(IReadOnlyList<BlockedAddress> blocked, CancellationToken cancellationToken)
    {
        using var process = Start();
        await process.StandardInput.WriteAsync(NftablesScript.Create(blocked).AsMemory(), cancellationToken);
        process.StandardInput.Close();
        var error = await process.StandardError.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"nft ended with {process.ExitCode}. {error}");
        }
    }

    private static Process Start()
    {
        try
        {
            return Process.Start(new ProcessStartInfo(Nft, ["-f", "-"])
            {
                RedirectStandardInput = true,
                RedirectStandardError = true,
            })!;
        }
        catch (Win32Exception exception)
        {
            throw new NoFirewallException($"{Nft} cannot be started. Install the package nftables. {exception.Message}");
        }
    }
}
