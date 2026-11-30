using System.Net;
using System.Net.Sockets;

namespace SimTraceHub.Agent.Core.Config;

/// <summary>
/// Which platform addresses the agent accepts. HTTPS is required on the internet; plain HTTP is allowed only for
/// this PC and private home/office networks (e.g. the platform running on another PC in the same LAN).
/// </summary>
public static class PlatformAddress
{
    /// <summary>The online platform (site and API share the domain).</summary>
    public const string Default = "https://simtracehub.com/";

    /// <summary>Development only: points an agent that is not signed in to another platform, e.g. http://localhost:5080/.</summary>
    public const string OverrideVariable = "SIMTRACEHUB_API_URL";

    /// <summary>Address used to sign in: the override when it is set and valid, else <see cref="Default"/>.</summary>
    public static string ForSignIn(string? overrideValue) => TryValidate(overrideValue, out var uri, out _) ? uri.ToString() : Default;

    /// <summary>Site of a platform, opened by the tray menu (dev convention: API on 5080, web on 3000).</summary>
    public static string WebFor(Uri api) => api.Port == 5080 ? $"{api.Scheme}://{api.Host}:3000/" : $"{api.Scheme}://{api.Authority}/";

    public static bool TryValidate(string? value, out Uri uri, out string? error)
    {
        uri = null!;
        error = null;
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https"))
        {
            error = "Endereço da plataforma inválido.";
            return false;
        }
        if (parsed.Scheme == "http" && !IsLocalNetwork(parsed))
        {
            error = "Use HTTPS para plataformas na internet. HTTP só é aceito neste PC ou na rede local.";
            return false;
        }
        uri = new Uri(parsed.ToString().TrimEnd('/') + "/");
        return true;
    }

    public static bool IsLocalNetwork(Uri uri)
    {
        if (uri.IsLoopback) return true;
        var host = uri.IdnHost;
        if (host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".lan", StringComparison.OrdinalIgnoreCase))
            return true;
        return IPAddress.TryParse(host, out var ip) && IsPrivate(ip);
    }

    public static bool IsPrivate(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;
        if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6UniqueLocal || ip.IsIPv6LinkLocal;
        var b = ip.GetAddressBytes();
        return b[0] == 10
               || (b[0] == 172 && b[1] is >= 16 and <= 31)
               || (b[0] == 192 && b[1] == 168)
               || (b[0] == 100 && b[1] is >= 64 and <= 127); // CGNAT range used by VPNs such as Tailscale
    }
}
