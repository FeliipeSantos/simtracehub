namespace SimTraceHub.Domain.Telemetry;

/// <summary>
/// One telemetry sample. Stored in a TimescaleDB hypertable partitioned by <see cref="Time"/>.
/// Key is (SessionId, Time) rather than a UUID: hypertables require the time column in every unique index,
/// and a per-sample UUID would only add 16 bytes to the heaviest table.
/// Core channels are columns (fast, typed); simulator-specific channels go to <see cref="Extra"/> (JSONB),
/// so new channels do not require schema changes. All channels are optional because simulators differ.
/// </summary>
public sealed class TelemetrySample
{
    public Guid SessionId { get; set; }
    public DateTime Time { get; set; }
    public int LapNumber { get; set; }
    public float? DistanceMeters { get; set; }
    public float? SpeedKph { get; set; }
    /// <summary>0..1</summary>
    public float? Throttle { get; set; }
    /// <summary>0..1</summary>
    public float? Brake { get; set; }
    public float? Rpm { get; set; }
    /// <summary>-1 = reverse, 0 = neutral.</summary>
    public short? Gear { get; set; }
    /// <summary>Degrees, negative = left.</summary>
    public float? SteeringAngle { get; set; }
    public float? PositionX { get; set; }
    public float? PositionY { get; set; }
    public float? PositionZ { get; set; }
    public float? TyreTempFl { get; set; }
    public float? TyreTempFr { get; set; }
    public float? TyreTempRl { get; set; }
    public float? TyreTempRr { get; set; }
    /// <summary>JSON object with additional channels (name → number).</summary>
    public string? Extra { get; set; }
}

/// <summary>Channel names accepted by the API, mapped to the columns above.</summary>
public static class TelemetryChannels
{
    public const string Distance = "distance";
    public const string Speed = "speed";
    public const string Throttle = "throttle";
    public const string Brake = "brake";
    public const string Rpm = "rpm";
    public const string Gear = "gear";
    public const string Steering = "steering";
    public const string PositionX = "posX";
    public const string PositionY = "posY";
    public const string PositionZ = "posZ";
    public const string TyreTempFl = "tyreTempFL";
    public const string TyreTempFr = "tyreTempFR";
    public const string TyreTempRl = "tyreTempRL";
    public const string TyreTempRr = "tyreTempRR";
    /// <summary>Normalised steering input (-1..1) from <see cref="TelemetrySample.Extra"/>, for games without the wheel angle.</summary>
    public const string SteerInput = "steerInput";

    public static readonly IReadOnlyList<string> All =
    [
        Distance, Speed, Throttle, Brake, Rpm, Gear, Steering, PositionX, PositionY, PositionZ,
        TyreTempFl, TyreTempFr, TyreTempRl, TyreTempRr, SteerInput,
    ];

    public static float? Read(TelemetrySample s, string channel) => channel switch
    {
        Distance => s.DistanceMeters,
        Speed => s.SpeedKph,
        Throttle => s.Throttle,
        Brake => s.Brake,
        Rpm => s.Rpm,
        Gear => s.Gear,
        Steering => s.SteeringAngle,
        PositionX => s.PositionX,
        PositionY => s.PositionY,
        PositionZ => s.PositionZ,
        TyreTempFl => s.TyreTempFl,
        TyreTempFr => s.TyreTempFr,
        TyreTempRl => s.TyreTempRl,
        TyreTempRr => s.TyreTempRr,
        SteerInput => ReadExtra(s.Extra, SteerInput),
        _ => null,
    };

    public static float? ReadExtra(string? extra, string name)
    {
        if (string.IsNullOrEmpty(extra) || !extra.Contains(name, StringComparison.Ordinal)) return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(extra);
            return doc.RootElement.TryGetProperty(name, out var v) && v.TryGetDouble(out var d) ? (float)d : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
