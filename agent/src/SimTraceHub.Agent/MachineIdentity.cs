using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace SimTraceHub.Agent;

/// <summary>
/// Anonymous, stable id of this computer and Windows user: SHA-256 of the Windows MachineGuid and the user SID.
/// Sent at sign-in so signing in again on the same PC replaces its previous device. The raw ids never leave the PC.
/// </summary>
internal static class MachineIdentity
{
    public static string? Get()
    {
        try
        {
            using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            var machineGuid = key?.GetValue("MachineGuid") as string;
            if (string.IsNullOrEmpty(machineGuid)) return null;
            var sid = WindowsIdentity.GetCurrent().User?.Value ?? string.Empty;
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"simtracehub-agent|{machineGuid}|{sid}"));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
