using System.Runtime.InteropServices;
using SimTraceHub.Agent.Core.Config;

namespace SimTraceHub.Agent;

internal static class Program
{
    public static readonly string Version =
        typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static readonly string DataDirectory =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimTraceHub", "Agent");

    [STAThread]
    private static void Main(string[] args)
    {
        // One agent per Windows user.
        using var mutex = new Mutex(true, @"Local\SimTraceHubAgent", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("O SimTraceHub Agent já está em execução (ícone perto do relógio).", "SimTraceHub Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // 1 ms timer resolution so the 60 Hz capture loop sleeps accurately (released on exit).
        NativeMethods.timeBeginPeriod(1);
        var log = new AgentLog(DataDirectory);
        try
        {
            ApplicationConfiguration.Initialize();
            Application.ThreadException += (_, e) => log.Error("UI error", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Error("Unhandled error", e.ExceptionObject as Exception);

            var store = new SettingsStore(DataDirectory, new DpapiProtector());
            using var context = new TrayContext(store, log, startMinimized: args.Contains("--minimized"));
            Application.Run(context);
        }
        finally
        {
            NativeMethods.timeEndPeriod(1);
        }
    }
}

internal static class NativeMethods
{
    [DllImport("winmm.dll")]
    internal static extern uint timeBeginPeriod(uint period);

    [DllImport("winmm.dll")]
    internal static extern uint timeEndPeriod(uint period);
}

/// <summary>Encrypts the device key with DPAPI for the current Windows user.</summary>
internal sealed class DpapiProtector : ISecretProtector
{
    private static readonly byte[] Entropy = "SimTraceHub.Agent.DeviceKey.v1"u8.ToArray();

    public string Protect(string plain) => Convert.ToBase64String(
        System.Security.Cryptography.ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(plain), Entropy,
            System.Security.Cryptography.DataProtectionScope.CurrentUser));

    public string Unprotect(string protectedValue) => System.Text.Encoding.UTF8.GetString(
        System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), Entropy,
            System.Security.Cryptography.DataProtectionScope.CurrentUser));
}

/// <summary>Start with Windows via HKCU\...\Run (per user, no admin rights).</summary>
internal static class AutoStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "SimTraceHubAgent";

    public static bool IsEnabled()
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
        return key?.GetValue(Name) is string;
    }

    public static void Set(bool enabled)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\" --minimized");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
