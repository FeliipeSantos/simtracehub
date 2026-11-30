using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Catalog;

/// <summary>
/// Simulators, tracks and cars are identified by a client-supplied code (lower-case, trimmed).
/// They are created on first use; display names can be curated later without touching telemetry.
/// </summary>
public static class CatalogCode
{
    public const int MaxLength = 64;

    public static string Normalize(string code)
    {
        var value = code.Trim().ToLowerInvariant();
        if (value.Length is 0 or > MaxLength)
            throw new DomainException("invalid_catalog_code", $"Catalog codes must have between 1 and {MaxLength} characters.");
        return value;
    }
}

public sealed class Simulator : Entity
{
    private Simulator() { }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
}

public sealed class Track : Entity
{
    private Track() { }

    public Guid SimulatorId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public float? LengthMeters { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Track limits (left and right edges in the game's world X/Z coordinates) as JSON, maintained by an administrator.
    /// Null until someone registers them.
    /// </summary>
    public string? LimitsJson { get; private set; }
    public DateTime? LimitsUpdatedAt { get; private set; }

    public Simulator? Simulator { get; private set; }

    public void SetLimits(string limitsJson, DateTime utcNow)
    {
        LimitsJson = limitsJson;
        LimitsUpdatedAt = utcNow;
    }

    public void ClearLimits()
    {
        LimitsJson = null;
        LimitsUpdatedAt = null;
    }
}

/// <summary>A driver asking for the limits of a track to be registered. One per driver and track.</summary>
public sealed class TrackLimitRequest : Entity
{
    private TrackLimitRequest() { }

    public Guid TrackId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public Track? Track { get; private set; }

    public static TrackLimitRequest Create(Guid trackId, Guid userId, DateTime utcNow) =>
        new() { TrackId = trackId, UserId = userId, CreatedAt = utcNow };
}

public sealed class Car : Entity
{
    private Car() { }

    public Guid SimulatorId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? CarClass { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public Simulator? Simulator { get; private set; }
}
