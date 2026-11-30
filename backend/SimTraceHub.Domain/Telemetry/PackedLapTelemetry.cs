namespace SimTraceHub.Domain.Telemetry;

/// <summary>
/// The telemetry of one finished lap, stored as a single compressed column-oriented blob instead of one row per sample.
/// Raw <see cref="TelemetrySample"/> rows only live while a lap is being driven; the worker then packs them here and
/// deletes them, which cuts the storage of a lap by more than an order of magnitude. Keyed by session and lap number
/// (not by lap id) so laps without a <c>Lap</c> row (out laps) are packed too.
/// </summary>
public sealed class PackedLapTelemetry
{
    public Guid SessionId { get; set; }
    public int LapNumber { get; set; }
    public int SampleCount { get; set; }
    /// <summary>Time of the first and last sample: lets time-window reads skip blobs outside the window.</summary>
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }
    /// <summary>Codec version of <see cref="Data"/>.</summary>
    public short Format { get; set; }
    /// <summary>Gzip of the column-oriented encoding (see LapTelemetryCodec).</summary>
    public byte[] Data { get; set; } = [];
    public DateTime PackedAt { get; set; }
}
