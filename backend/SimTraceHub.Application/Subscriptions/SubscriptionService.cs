using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Devices;
using SimTraceHub.Domain.Subscriptions;

namespace SimTraceHub.Application.Subscriptions;

public sealed record PlanLimitsDto(int MaxDevices, int? MaxSessionsPerMonth, int TelemetryRetentionDays, long StorageLimitMb);

public sealed record UsageDto(int ActiveDevices, int SessionsThisMonth);

public sealed record SubscriptionDto(string Plan, string PlanName, string Status, DateTime StartedAt, DateTime? CurrentPeriodEnd,
    PlanLimitsDto Limits, IReadOnlyList<string> Features, UsageDto Usage);

/// <summary>Read-only view of the user's plan. Payment gateway integration is intentionally out of scope.</summary>
public sealed class SubscriptionService(IAppDbContext db, TimeProvider clock)
{
    public async Task<SubscriptionDto> GetMineAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var sub = await db.Subscriptions.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, ct);
        var plan = sub?.EffectivePlan(now) ?? PlanCatalog.Free;

        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var devices = await db.Devices.CountAsync(d => d.UserId == userId && d.Status == DeviceStatus.Active, ct);
        var sessions = await db.Sessions.CountAsync(s => s.UserId == userId && s.StartedAt >= monthStart, ct);

        return new SubscriptionDto(
            plan.Code.ToString().ToLowerInvariant(),
            plan.Name,
            (sub?.Status ?? SubscriptionStatus.Active).ToString().ToLowerInvariant(),
            sub?.StartedAt ?? now,
            sub?.CurrentPeriodEnd,
            new PlanLimitsDto(plan.MaxDevices, plan.MaxSessionsPerMonth, plan.TelemetryRetentionDays, plan.StorageLimitMb),
            plan.Features,
            new UsageDto(devices, sessions));
    }
}
