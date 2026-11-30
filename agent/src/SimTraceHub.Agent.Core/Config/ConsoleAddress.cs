using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace SimTraceHub.Agent.Core.Config;

/// <summary>A game console (PS5, Xbox) on the home network that sends its telemetry to this PC.</summary>
public static class ConsoleAddress
{
    /// <summary>
    /// Finds a private IPv4 address in what the user typed or pasted: tolerates spaces, commas, invisible characters, leading
    /// zeros (always decimal) and text around it. Never this PC, never an internet address.
    /// </summary>
    public static bool TryParse(string? value, out IPAddress address)
    {
        address = IPAddress.None;
        var text = string.Concat((value ?? string.Empty).Where(c => char.IsAscii(c) && !char.IsControl(c)));
        var matches = System.Text.RegularExpressions.Regex.Matches(text,
            @"(?<![0-9.,])\s*([0-9]{1,3})\s*[.,]\s*([0-9]{1,3})\s*[.,]\s*([0-9]{1,3})\s*[.,]\s*([0-9]{1,3})(?![0-9]|[.,]\s*[0-9]|[A-Za-z])");
        if (matches.Count != 1) return false;
        var octets = Enumerable.Range(1, 4).Select(i => int.Parse(matches[0].Groups[i].Value)).ToArray();
        if (octets.Any(o => o > 255)) return false;
        var ip = new IPAddress(octets.Select(o => (byte)o).ToArray());
        if (IPAddress.IsLoopback(ip) || !PlatformAddress.IsPrivate(ip)) return false;
        address = ip;
        return true;
    }

    /// <summary>Addresses of this PC on the local network (interfaces with a gateway): what the user types in the console.</summary>
    public static IReadOnlyList<string> ThisPc()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => n.GetIPProperties())
                .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(p => p.UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && PlatformAddress.IsPrivate(a))
                .Select(a => a.ToString())
                .Distinct()
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
