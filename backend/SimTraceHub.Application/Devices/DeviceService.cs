using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Common;
using SimTraceHub.Domain.Devices;
using SimTraceHub.Domain.Subscriptions;

namespace SimTraceHub.Application.Devices;

/// <param name="MachineId">Anonymous id of the computer (see <see cref="Device.MachineId"/>); optional for older agents.</param>
public sealed record RegisterDeviceRequest(string Name, string? AppVersion, string? Platform, string? MachineId = null);

public sealed record DeviceDto(Guid Id, string Name, string? AppVersion, string? Platform, string Status, string KeyPrefix,
    DateTime? LastSeenAt, DateTime CreatedAt, DateTime? RevokedAt)
{
    public static DeviceDto From(Device d) => new(d.Id, d.Name, d.AppVersion, d.Platform,
        d.Status.ToString().ToLowerInvariant(), d.KeyPrefix, d.LastSeenAt, d.CreatedAt, d.RevokedAt);
}

/// <summary>Returned once at registration. <see cref="DeviceKey"/> is never shown again.</summary>
public sealed record DeviceRegistered(DeviceDto Device, string DeviceKey);

/// <summary>Identity of an authenticated device.</summary>
public sealed record DevicePrincipal(Guid DeviceId, Guid UserId);

/// <summary>
/// Device keys look like <c>sth_dev_{prefix}_{secret}</c>. The prefix is a public lookup handle;
/// the server stores only SHA-256(full key) and compares in constant time.
/// </summary>
public static class DeviceKey
{
    public const string Scheme = "sth_dev_";
    private const int PrefixLength = 12;

    public static (string Key, string Prefix, string Hash) Generate()
    {
        var prefix = Secrets.NewToken(9).Replace("-", "x").Replace("_", "y")[..PrefixLength].ToLowerInvariant();
        var key = $"{Scheme}{prefix}_{Secrets.NewToken(32)}";
        return (key, prefix, Secrets.Sha256Hex(key));
    }

    public static bool TryGetPrefix(string? key, out string prefix)
    {
        prefix = string.Empty;
        if (string.IsNullOrEmpty(key) || key.Length > 128 || !key.StartsWith(Scheme, StringComparison.Ordinal)) return false;
        var rest = key.AsSpan(Scheme.Length);
        var sep = rest.IndexOf('_');
        if (sep != PrefixLength) return false;
        prefix = rest[..sep].ToString();
        return true;
    }
}

public sealed class DeviceService(IAppDbContext db, TimeProvider clock)
{
    public async Task<DeviceRegistered> RegisterAsync(Guid userId, RegisterDeviceRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var subscription = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        var plan = subscription?.EffectivePlan(now) ?? PlanCatalog.Free;

        // Signing in again on the same computer replaces its previous device (it never costs another slot).
        // Devices registered by older agents (no machine id) match by computer name and platform.
        var name = (request.Name ?? string.Empty).Trim();
        var machineId = string.IsNullOrWhiteSpace(request.MachineId) ? null : request.MachineId.Trim();
        var previous = await db.Devices
            .Where(d => d.UserId == userId && d.Status == DeviceStatus.Active)
            .Where(d => machineId != null
                        && (d.MachineId == machineId || (d.MachineId == null && d.Name == name && d.Platform == request.Platform)))
            .ToListAsync(ct);
        foreach (var old in previous) old.Revoke(now);

        var activeDevices = await db.Devices.CountAsync(d => d.UserId == userId && d.Status == DeviceStatus.Active, ct) - previous.Count;
        if (activeDevices >= plan.MaxDevices)
            throw new ForbiddenException("device_limit_reached",
                $"Your plan allows {plan.MaxDevices} active devices. Revoke one before adding another.");

        var (key, prefix, hash) = DeviceKey.Generate();
        Device device;
        try
        {
            device = Device.Register(userId, request.Name ?? string.Empty, request.AppVersion, request.Platform, prefix, hash, machineId);
        }
        catch (DomainException ex)
        {
            throw ValidationException.Single("name", ex.Message);
        }

        db.Devices.Add(device);
        await db.SaveChangesAsync(ct);
        return new DeviceRegistered(DeviceDto.From(device), key);
    }

    public async Task<IReadOnlyList<DeviceDto>> ListAsync(Guid userId, CancellationToken ct) =>
        (await db.Devices.AsNoTracking().Where(d => d.UserId == userId)
            .OrderBy(d => d.Status).ThenByDescending(d => d.CreatedAt).ToListAsync(ct))
        .Select(DeviceDto.From).ToList();

    public async Task<DeviceDto> GetAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId, ct)
                     ?? throw new NotFoundException("Device");
        return DeviceDto.From(device);
    }

    /// <summary>The agent signing out: frees the plan slot of its own device.</summary>
    public async Task RevokeSelfAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId, ct);
        if (device is null) return;
        device.Revoke(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
    }

    public async Task<DeviceDto> RevokeAsync(Guid userId, Guid deviceId, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.UserId == userId, ct)
                     ?? throw new NotFoundException("Device");
        device.Revoke(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return DeviceDto.From(device);
    }

    /// <summary>Disconnects every desktop agent of the driver; each one must sign in again. Returns how many were revoked.</summary>
    public async Task<int> RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        var devices = await db.Devices.Where(d => d.UserId == userId && d.Status == DeviceStatus.Active).ToListAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var d in devices) d.Revoke(now);
        await db.SaveChangesAsync(ct);
        return devices.Count;
    }

    /// <summary>Validates a device key. Returns null for unknown, revoked or malformed keys.</summary>
    public async Task<DevicePrincipal?> AuthenticateAsync(string? key, string? appVersion, CancellationToken ct)
    {
        if (!DeviceKey.TryGetPrefix(key, out var prefix)) return null;

        var device = await db.Devices.FirstOrDefaultAsync(d => d.KeyPrefix == prefix, ct);
        if (device is null || !device.IsActive) return null;
        if (!Secrets.FixedTimeEqualsHex(device.KeyHash, Secrets.Sha256Hex(key!))) return null;

        var userActive = await db.Users.AnyAsync(u => u.Id == device.UserId && u.IsActive, ct);
        if (!userActive) return null;

        if (device.Touch(clock.GetUtcNow().UtcDateTime, appVersion)) await db.SaveChangesAsync(ct);
        return new DevicePrincipal(device.Id, device.UserId);
    }
}
