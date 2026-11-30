using SimTraceHub.Domain.Common;

namespace SimTraceHub.Domain.Sessions;

/// <summary>A lap within a session. Timing comes from the simulator through the desktop app.</summary>
public sealed class Lap : AuditableEntity, IUserOwned
{
    public const int MaxSectors = 12;

    private Lap() { }

    public Guid SessionId { get; private set; }
    public Guid UserId { get; private set; }
    public int LapNumber { get; private set; }
    public int? LapTimeMs { get; private set; }
    public bool IsValid { get; private set; } = true;
    public DateTime? StartedAt { get; private set; }
    public int[] SectorTimesMs { get; private set; } = [];
    /// <summary>"dry" or "wet" at the end of the lap, as reported by the game (null = not reported).</summary>
    public string? TrackCondition { get; private set; }
    /// <summary>Tyre compound as the game names it (e.g. "dry_compound", "soft").</summary>
    public string? TyreCompound { get; private set; }
    /// <summary>Air temperature (°C) at the end of the lap.</summary>
    public float? AirTempC { get; private set; }
    /// <summary>Track surface temperature (°C) at the end of the lap.</summary>
    public float? TrackTempC { get; private set; }

    /// <summary>What the lap is, from the pits and flags reported by the game. Null: not enough to tell.</summary>
    public string? Kind { get; private set; }

    public const int MaxCompoundLength = 40;
    public const string PaceKind = "pace";
    public static readonly string[] Kinds = [PaceKind, "out", "in", "pit", "start", "caution"];
    public static readonly string[] TrackConditions = ["dry", "wet"];

    public RaceSession? Session { get; private set; }
    public LapResult? Result { get; private set; }

    public static Lap Create(Guid sessionId, Guid userId, int lapNumber)
    {
        if (lapNumber < 0) throw new DomainException("invalid_lap_number", "lapNumber must be >= 0.");
        return new Lap { SessionId = sessionId, UserId = userId, LapNumber = lapNumber };
    }

    /// <summary>Applies timing information. Null values keep what is already known (partial updates across batches).</summary>
    public void UpdateTiming(int? lapTimeMs, bool? isValid, DateTime? startedAtUtc, int[]? sectorTimesMs)
    {
        if (lapTimeMs is < 0) throw new DomainException("invalid_lap_time", "lapTimeMs must be >= 0.");
        if (sectorTimesMs is { Length: > MaxSectors })
            throw new DomainException("invalid_sectors", $"At most {MaxSectors} sectors are supported.");
        if (sectorTimesMs is not null && sectorTimesMs.Any(s => s < 0))
            throw new DomainException("invalid_sectors", "Sector times must be >= 0.");

        if (lapTimeMs is not null) LapTimeMs = lapTimeMs;
        if (isValid is not null) IsValid = isValid.Value;
        if (startedAtUtc is not null) StartedAt = startedAtUtc;
        if (sectorTimesMs is not null) SectorTimesMs = sectorTimesMs;

        // Sectors of a timed lap must add up to the lap time; anything else is a capture error and is not shown as data.
        if (LapTimeMs is > 0 && SectorTimesMs.Length > 0 && !SectorsMatchLapTime(SectorTimesMs, LapTimeMs.Value))
            SectorTimesMs = [];
    }

    /// <summary>Track condition and tyre compound at the end of the lap. Null values keep what is known.</summary>
    public void UpdateConditions(string? trackCondition, string? tyreCompound, float? airTempC = null, float? trackTempC = null)
    {
        if (airTempC is not null)
        {
            if (!float.IsFinite(airTempC.Value) || airTempC is < -50 or > 100) throw new DomainException("invalid_air_temp", "airTempC out of range.");
            AirTempC = MathF.Round(airTempC.Value, 1);
        }
        if (trackTempC is not null)
        {
            if (!float.IsFinite(trackTempC.Value) || trackTempC is < -50 or > 100) throw new DomainException("invalid_track_temp", "trackTempC out of range.");
            TrackTempC = MathF.Round(trackTempC.Value, 1);
        }
        if (trackCondition is not null)
        {
            var c = trackCondition.Trim().ToLowerInvariant();
            if (!TrackConditions.Contains(c)) throw new DomainException("invalid_track_condition", "trackCondition must be 'dry' or 'wet'.");
            TrackCondition = c;
        }
        if (!string.IsNullOrWhiteSpace(tyreCompound))
        {
            var t = tyreCompound.Trim();
            if (t.Length > MaxCompoundLength) throw new DomainException("invalid_tyre_compound", $"tyreCompound must be at most {MaxCompoundLength} characters.");
            TyreCompound = t;
        }
    }

    /// <summary>Null keeps what is known.</summary>
    public void UpdateKind(string? kind)
    {
        if (kind is null) return;
        if (!Kinds.Contains(kind)) throw new DomainException("invalid_lap_kind", $"kind must be one of: {string.Join(", ", Kinds)}.");
        Kind = kind;
    }

    /// <summary>Tolerance for rounding of each sector by the simulator.</summary>
    public const int SectorSumToleranceMs = 100;

    public static bool SectorsMatchLapTime(int[] sectorTimesMs, int lapTimeMs) =>
        sectorTimesMs.Length >= 2
        && sectorTimesMs.All(s => s > 0)
        && Math.Abs(sectorTimesMs.Sum(s => (long)s) - lapTimeMs) <= SectorSumToleranceMs;
}

/// <summary>Consolidated indicators of a lap, computed from its telemetry by the worker.</summary>
public sealed class LapResult : Entity, IUserOwned
{
    private LapResult() { }

    public Guid LapId { get; private set; }
    public Guid UserId { get; private set; }
    public int SampleCount { get; private set; }
    public float? MaxSpeedKph { get; private set; }
    public float? AvgSpeedKph { get; private set; }

    /// <summary>Share of samples with throttle at or above 98 %.</summary>
    public float? FullThrottleRatio { get; private set; }

    /// <summary>Share of samples with brake pressure at or above 5 %.</summary>
    public float? BrakingRatio { get; private set; }

    public DateTime ComputedAt { get; private set; }

    public static LapResult For(Guid lapId, Guid userId) => new() { LapId = lapId, UserId = userId };

    public void Update(int sampleCount, float? maxSpeed, float? avgSpeed, float? fullThrottle, float? braking, DateTime utcNow)
    {
        SampleCount = sampleCount;
        MaxSpeedKph = maxSpeed;
        AvgSpeedKph = avgSpeed;
        FullThrottleRatio = fullThrottle;
        BrakingRatio = braking;
        ComputedAt = utcNow;
    }
}
