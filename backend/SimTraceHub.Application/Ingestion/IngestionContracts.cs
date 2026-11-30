namespace SimTraceHub.Application.Ingestion;

/// <summary>
/// Telemetry batch contract, schema version 1. Simulator-agnostic: the desktop app is responsible for mapping each
/// simulator's native format to these channels. Documented in docs/api.md ("Contrato de telemetria v1").
/// </summary>
public sealed class TelemetryBatchV1
{
    /// <summary>Client-generated id. Retrying with the same id is safe (idempotent).</summary>
    public Guid BatchId { get; set; }

    public int SchemaVersion { get; set; }

    public BatchSessionV1? Session { get; set; }

    /// <summary>Lap timing known so far (may be partial; later batches can complete it).</summary>
    public List<BatchLapV1>? Laps { get; set; }

    public List<BatchSampleV1>? Samples { get; set; }

    /// <summary>True on the last batch of a session.</summary>
    public bool SessionCompleted { get; set; }
}

public sealed class BatchSessionV1
{
    public string ClientSessionId { get; set; } = string.Empty;
    public string Simulator { get; set; } = string.Empty;
    public string Track { get; set; } = string.Empty;
    public string Car { get; set; } = string.Empty;
    public string? SessionType { get; set; }
    public DateTimeOffset StartedAt { get; set; }
}

public sealed class BatchLapV1
{
    public int LapNumber { get; set; }
    public int? LapTimeMs { get; set; }
    public bool? IsValid { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public int[]? SectorTimesMs { get; set; }
    /// <summary>"dry" | "wet" (optional).</summary>
    public string? TrackCondition { get; set; }
    /// <summary>Tyre compound as the game names it (optional, max 40 characters).</summary>
    public string? TyreCompound { get; set; }
    /// <summary>Air and track temperatures in °C (optional, -50..100).</summary>
    public float? AirTempC { get; set; }
    public float? TrackTempC { get; set; }
    /// <summary>"pace" | "out" | "in" | "pit" | "start" | "caution" (optional: the game does not report enough to tell).</summary>
    public string? Kind { get; set; }
}

public sealed class BatchSampleV1
{
    /// <summary>Sample timestamp (ISO 8601 with offset; stored as UTC).</summary>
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
    public TyreTempsV1? TyreTemp { get; set; }
    /// <summary>Additional numeric channels, e.g. {"fuel": 41.2}. Stored as JSONB.</summary>
    public Dictionary<string, double>? Extra { get; set; }
}

public sealed class TyreTempsV1
{
    public float? Fl { get; set; }
    public float? Fr { get; set; }
    public float? Rl { get; set; }
    public float? Rr { get; set; }
}

public sealed record IngestionReceiptDto(
    Guid BatchId,
    string Status,
    Guid SessionId,
    int SamplesReceived,
    int SamplesInserted,
    int LapsReceived,
    bool Duplicate,
    DateTime ReceivedAt,
    DateTime? ProcessedAt,
    string? LastError);

public sealed class IngestionOptions
{
    public const string SectionName = "Ingestion";

    public static readonly IReadOnlyList<int> SupportedSchemaVersions = [1];

    public int MaxSamplesPerBatch { get; set; } = 20_000;
    public int MaxLapsPerBatch { get; set; } = 500;
    public int MaxExtraChannels { get; set; } = 32;
    /// <summary>Upper bound for the decompressed request body.</summary>
    public int MaxPayloadBytes { get; set; } = 16 * 1024 * 1024;
    /// <summary>Samples timestamped further in the future than this are rejected (clock skew tolerance).</summary>
    public int MaxFutureSkewMinutes { get; set; } = 10;
    public bool StoreRawPayload { get; set; } = true;
}
