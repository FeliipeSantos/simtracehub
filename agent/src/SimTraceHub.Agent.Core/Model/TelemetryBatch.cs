using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimTraceHub.Agent.Core.Model;

// Mirror of the SimTraceHub Cloud ingestion contract, schema v1 (docs/api.md).

public sealed class TelemetryBatch
{
    public Guid BatchId { get; set; }
    public int SchemaVersion { get; set; } = 1;
    public BatchSession Session { get; set; } = new();
    public List<BatchLap> Laps { get; set; } = [];
    public List<BatchSample> Samples { get; set; } = [];
    public bool SessionCompleted { get; set; }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed class BatchSession
{
    public string ClientSessionId { get; set; } = string.Empty;
    public string Simulator { get; set; } = string.Empty;
    public string Track { get; set; } = string.Empty;
    public string Car { get; set; } = string.Empty;
    public string? SessionType { get; set; }
    public DateTimeOffset StartedAt { get; set; }
}

public sealed class BatchLap
{
    public int LapNumber { get; set; }
    public int? LapTimeMs { get; set; }
    public bool? IsValid { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public int[]? SectorTimesMs { get; set; }
    /// <summary>"dry" | "wet", at the end of the lap.</summary>
    public string? TrackCondition { get; set; }
    public string? TyreCompound { get; set; }
    /// <summary>Air and track temperatures (°C) at the end of the lap.</summary>
    public float? AirTempC { get; set; }
    public float? TrackTempC { get; set; }
    /// <summary>pace | out | in | pit | start | caution (null = the game does not report enough to tell).</summary>
    public string? Kind { get; set; }
}

public sealed class BatchSample
{
    public DateTimeOffset T { get; set; }
    public int Lap { get; set; }
    public float? Distance { get; set; }
    public float? Speed { get; set; }
    public float? Throttle { get; set; }
    public float? Brake { get; set; }
    public float? Rpm { get; set; }
    public short? Gear { get; set; }
    public float? Steering { get; set; }
    public float? PosX { get; set; }
    public float? PosY { get; set; }
    public float? PosZ { get; set; }
    public TyreTemps? TyreTemp { get; set; }
    public Dictionary<string, double>? Extra { get; set; }
}

public sealed class TyreTemps
{
    public float? Fl { get; set; }
    public float? Fr { get; set; }
    public float? Rl { get; set; }
    public float? Rr { get; set; }
}
