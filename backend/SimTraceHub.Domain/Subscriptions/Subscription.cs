using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Subscriptions;

public enum PlanCode
{
    Free = 0,
    Pro = 1,
}

public enum SubscriptionStatus
{
    Active = 0,
    Canceled = 1,
    Expired = 2,
}

/// <summary>
/// Plan limits. Values are placeholders until the commercial model is defined (see docs/architecture.md, "Pendências").
/// Null means "no limit".
/// </summary>
public sealed record PlanDefinition(
    PlanCode Code,
    string Name,
    int MaxDevices,
    int? MaxSessionsPerMonth,
    int TelemetryRetentionDays,
    long StorageLimitMb,
    IReadOnlyList<string> Features);

public static class PlanCatalog
{
    public static readonly PlanDefinition Free = new(PlanCode.Free, "Free", MaxDevices: 2, MaxSessionsPerMonth: null,
        TelemetryRetentionDays: 30, StorageLimitMb: 1024, Features: ["telemetry", "lap_comparison"]);

    public static readonly PlanDefinition Pro = new(PlanCode.Pro, "Pro", MaxDevices: 10, MaxSessionsPerMonth: null,
        TelemetryRetentionDays: 365, StorageLimitMb: 20480, Features: ["telemetry", "lap_comparison", "export", "cross_driver_comparison"]);

    public static PlanDefinition Get(PlanCode code) => code switch
    {
        PlanCode.Pro => Pro,
        _ => Free,
    };
}

/// <summary>A user's plan. No payment gateway yet: subscriptions are created as Free on sign-up.</summary>
public sealed class Subscription : AuditableEntity, IUserOwned
{
    private Subscription() { }

    public Guid UserId { get; private set; }
    public PlanCode Plan { get; private set; }
    public SubscriptionStatus Status { get; private set; }
    public DateTime StartedAt { get; private set; }
    public DateTime? CurrentPeriodEnd { get; private set; }

    public static Subscription StartFree(Guid userId, DateTime utcNow) => new()
    {
        UserId = userId,
        Plan = PlanCode.Free,
        Status = SubscriptionStatus.Active,
        StartedAt = utcNow,
    };

    /// <summary>Effective plan: anything not active falls back to Free.</summary>
    public PlanDefinition EffectivePlan(DateTime utcNow)
    {
        var active = Status == SubscriptionStatus.Active && (CurrentPeriodEnd is null || CurrentPeriodEnd > utcNow);
        return active ? PlanCatalog.Get(Plan) : PlanCatalog.Free;
    }
}
