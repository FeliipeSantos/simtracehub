using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Devices;

public enum DeviceStatus
{
    Active = 0,
    Revoked = 1,
}

/// <summary>An installation of SimTraceHub Desktop, linked to one user and authenticated by its own key.</summary>
public sealed class Device : AuditableEntity, IUserOwned
{
    public const int NameMaxLength = 80;

    private Device() { }

    public Guid UserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? AppVersion { get; private set; }
    public string? Platform { get; private set; }
    public DeviceStatus Status { get; private set; } = DeviceStatus.Active;

    /// <summary>Public, non-secret part of the device key, used to look the device up.</summary>
    public string KeyPrefix { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the full device key. The key itself is never stored.</summary>
    public string KeyHash { get; private set; } = string.Empty;

    public DateTime? LastSeenAt { get; private set; }
    public DateTime? RevokedAt { get; private set; }
    /// <summary>
    /// Stable, anonymous id of the computer + Windows user (a hash computed by the agent). Signing in again on the same
    /// computer replaces the previous device instead of taking another slot of the plan.
    /// </summary>
    public string? MachineId { get; private set; }

    public const int MachineIdMaxLength = 64;

    public bool IsActive => Status == DeviceStatus.Active;

    public static Device Register(Guid userId, string name, string? appVersion, string? platform, string keyPrefix, string keyHash,
        string? machineId = null)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is 0 or > NameMaxLength)
            throw new DomainException("invalid_device_name", $"Device name must have between 1 and {NameMaxLength} characters.");

        return new Device
        {
            UserId = userId,
            Name = trimmed,
            AppVersion = Truncate(appVersion, 32),
            Platform = Truncate(platform, 32),
            KeyPrefix = keyPrefix,
            KeyHash = keyHash,
            MachineId = Truncate(machineId, MachineIdMaxLength),
        };
    }

    /// <summary>Records activity. Writes are throttled to one per minute to avoid a DB write per request.</summary>
    public bool Touch(DateTime utcNow, string? appVersion)
    {
        var changed = false;
        if (LastSeenAt is null || utcNow - LastSeenAt.Value > TimeSpan.FromMinutes(1))
        {
            LastSeenAt = utcNow;
            changed = true;
        }
        var version = Truncate(appVersion, 32);
        if (version is not null && version != AppVersion)
        {
            AppVersion = version;
            changed = true;
        }
        return changed;
    }

    public void Revoke(DateTime utcNow)
    {
        if (Status == DeviceStatus.Revoked) return;
        Status = DeviceStatus.Revoked;
        RevokedAt = utcNow;
    }

    private static string? Truncate(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var v = value.Trim();
        return v.Length > max ? v[..max] : v;
    }
}
