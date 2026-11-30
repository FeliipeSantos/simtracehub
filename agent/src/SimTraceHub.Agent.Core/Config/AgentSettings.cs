using System.Text.Json;

namespace SimTraceHub.Agent.Core.Config;

/// <summary>Protects secrets at rest (Windows DPAPI in the app; a pass-through in tests).</summary>
public interface ISecretProtector
{
    string Protect(string plain);
    string Unprotect(string protectedValue);
}

public sealed class AgentSettings
{
    /// <summary>SimTraceHub Cloud API.</summary>
    public string ApiBaseUrl { get; set; } = PlatformAddress.Default;
    /// <summary>Web platform, opened from the tray menu.</summary>
    public string WebBaseUrl { get; set; } = PlatformAddress.Default;
    public Guid? DeviceId { get; set; }
    public string? DeviceName { get; set; }
    /// <summary>Device key encrypted for the current Windows user (DPAPI). Never stored in plain text.</summary>
    public string? ProtectedDeviceKey { get; set; }
    public string? AccountEmail { get; set; }
    public int F1UdpPort { get; set; } = 20777;
    /// <summary>Local UDP ports that receive a copy of every F1 packet (for other telemetry apps running at the same time).</summary>
    public List<int> F1ForwardPorts { get; set; } = [];
    /// <summary>Console (PS5, Xbox) whose packets are accepted. Null: only the games on this PC.</summary>
    public string? F1ConsoleIp { get; set; }
    /// <summary>Simulator codes the user switched off in the agent page (all games are on by default).</summary>
    public List<string> DisabledGames { get; set; } = [];
    /// <summary>Set once the F1 of this PC and of the console can be switched separately (0.4.7).</summary>
    public bool F1ConsoleSplit { get; set; }
    public int SampleRateHz { get; set; } = 60;

    public const string F1Pc = "f1-25";
    public const string F1Console = "f1-25-console";

    /// <summary>
    /// Until 0.4.6 one switch covered both. The console starts on only for who was using it (address saved, F1 on).
    /// </summary>
    public void SplitF1Console()
    {
        if (F1ConsoleSplit) return;
        F1ConsoleSplit = true;
        if ((F1ConsoleIp is null || DisabledGames.Contains(F1Pc)) && !DisabledGames.Contains(F1Console)) DisabledGames.Add(F1Console);
    }

    /// <summary>
    /// Signed out: go to the given platform at the next sign-in, whatever address an older version saved.
    /// A signed-in agent keeps the platform its key belongs to.
    /// </summary>
    /// <returns>Whether the API address changed.</returns>
    public bool UsePlatformIfSignedOut(string apiBaseUrl)
    {
        if (IsPaired || ApiBaseUrl == apiBaseUrl) return false;
        ApiBaseUrl = apiBaseUrl;
        WebBaseUrl = PlatformAddress.WebFor(new Uri(apiBaseUrl));
        return true;
    }

    public bool IsPaired => DeviceId is not null && !string.IsNullOrEmpty(ProtectedDeviceKey);
}

/// <summary>Loads and saves settings.json under %LOCALAPPDATA%\SimTraceHub\Agent.</summary>
public sealed class SettingsStore(string directory, ISecretProtector protector)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();

    public string Directory { get; } = directory;
    private string FilePath => Path.Combine(Directory, "settings.json");

    public AgentSettings Load()
    {
        lock (_gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<AgentSettings>(File.ReadAllText(FilePath), Json) ?? new AgentSettings();
            }
            catch (JsonException)
            {
                // Corrupted file: start fresh (the user just signs in again).
            }
            return new AgentSettings();
        }
    }

    public void Save(AgentSettings settings)
    {
        lock (_gate)
        {
            System.IO.Directory.CreateDirectory(Directory);
            var temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, FilePath, overwrite: true);
        }
    }

    public string? ReadDeviceKey(AgentSettings settings)
    {
        if (string.IsNullOrEmpty(settings.ProtectedDeviceKey)) return null;
        try
        {
            return protector.Unprotect(settings.ProtectedDeviceKey);
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or FormatException)
        {
            return null; // e.g. settings copied from another Windows user
        }
    }

    public void StorePairing(AgentSettings settings, Guid deviceId, string deviceName, string deviceKey, string email)
    {
        settings.DeviceId = deviceId;
        settings.DeviceName = deviceName;
        settings.ProtectedDeviceKey = protector.Protect(deviceKey);
        settings.AccountEmail = email;
        Save(settings);
    }

    public void ClearPairing(AgentSettings settings)
    {
        settings.DeviceId = null;
        settings.DeviceName = null;
        settings.ProtectedDeviceKey = null;
        settings.AccountEmail = null;
        Save(settings);
    }
}

/// <summary>Small rolling file log (agent.log, 2 MB × 3). Never logs secrets.</summary>
public sealed class AgentLog(string directory)
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private readonly object _gate = new();
    private string FilePath => Path.Combine(directory, "agent.log");

    public void Info(string message) => Write("INF", message);

    public void Warn(string message) => Write("WRN", message);

    public void Error(string message, Exception? ex = null) => Write("ERR", ex is null ? message : $"{message}: {ex}");

    private void Write(string level, string message)
    {
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(directory);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > MaxBytes)
                {
                    for (var i = 2; i >= 1; i--)
                    {
                        var from = $"{FilePath}.{i}";
                        if (File.Exists(from)) File.Move(from, $"{FilePath}.{i + 1}", overwrite: true);
                    }
                    File.Move(FilePath, $"{FilePath}.1", overwrite: true);
                }
                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
            }
            catch (IOException)
            {
            }
        }
    }
}
