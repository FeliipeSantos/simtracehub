namespace SimTraceHub.Agent.Core.Model;

/// <summary>
/// One normalized reading from a game. Every source converts its native format to this shape; the recorder never
/// sees game-specific data. Units: speed km/h, pedals 0..1, steering degrees, temperatures °C, times in ms.
/// </summary>
public sealed class TelemetryFrame
{
    /// <summary>Simulator code, e.g. "ams2", "acc", "iracing".</summary>
    public required string Simulator { get; init; }
    public required string Track { get; init; }
    public required string Car { get; init; }
    /// <summary>
    /// The game does not report the track: it is empty until the source recognises it. The recorder holds the data
    /// meanwhile and drops it if the session ends without a track.
    /// </summary>
    public bool DeferredTrack { get; init; }
    /// <summary>practice | qualifying | race | hotlap | ... (null if unknown).</summary>
    public string? SessionType { get; init; }
    /// <summary>Game-provided session identity, when available (e.g. F1 sessionUID). A change starts a new session.</summary>
    public string? SessionKey { get; init; }

    /// <summary>True when the player is driving live (not in menus, replay or pause). Only these frames become samples.</summary>
    public bool IsDriving { get; init; }

    /// <summary>Monotonic update counter from the game (0 if the game has none). Used to skip duplicate reads.</summary>
    public long SimTick { get; init; }

    /// <summary>Lap currently being driven (1 = first lap; 0 = out lap / unknown).</summary>
    public int Lap { get; init; }
    /// <summary>Last completed lap time as reported by the game.</summary>
    public int? LastLapTimeMs { get; init; }
    /// <summary>Whether the game flagged the current lap as invalid (null = game does not report it).</summary>
    public bool? CurrentLapInvalid { get; init; }
    /// <summary>Validity of the last completed lap, when the game reports it directly.</summary>
    public bool? LastLapValid { get; init; }
    /// <summary>Individual sector times of the current lap known so far.</summary>
    public int[]? CurrentLapSectorsMs { get; init; }
    /// <summary>Individual sector times of the last completed lap, when the game reports them.</summary>
    public int[]? LastLapSectorsMs { get; init; }

    /// <summary>In the pit lane, box or garage (null = the game does not report it).</summary>
    public bool? InPit { get; init; }
    /// <summary>Yellow flag or safety car.</summary>
    public bool Caution { get; init; }

    /// <summary>Track surface: "dry" or "wet" (null = the game does not report it).</summary>
    public string? TrackCondition { get; init; }
    /// <summary>Tyre compound as the game names it (e.g. "dry_compound"), null when unknown.</summary>
    public string? TyreCompound { get; init; }
    /// <summary>Air temperature (°C), when the game reports it.</summary>
    public float? AirTempC { get; init; }
    /// <summary>Track surface temperature (°C), when the game reports it.</summary>
    public float? TrackTempC { get; init; }

    public float? Distance { get; init; }
    public float? Speed { get; init; }
    public float? Throttle { get; init; }
    public float? Brake { get; init; }
    public float? Rpm { get; init; }
    public short? Gear { get; init; }
    public float? Steering { get; init; }
    public float? PosX { get; init; }
    public float? PosY { get; init; }
    public float? PosZ { get; init; }
    public float? TyreTempFl { get; init; }
    public float? TyreTempFr { get; init; }
    public float? TyreTempRl { get; init; }
    public float? TyreTempRr { get; init; }
    /// <summary>Game-specific extra channels (sent in the batch "extra" object).</summary>
    public Dictionary<string, double>? Extra { get; init; }
}

public static class Codes
{
    /// <summary>Turns a game name into a catalog code: lower-case, ascii, dashes, max 64 chars.</summary>
    public static string Slug(string? value, string fallback = "unknown")
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        var normalized = value.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(normalized.Length);
        var dash = false;
        foreach (var c in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                dash = false;
            }
            else if (!dash && sb.Length > 0)
            {
                sb.Append('-');
                dash = true;
            }
        }
        var slug = sb.ToString().Trim('-');
        if (slug.Length > 64) slug = slug[..64].Trim('-');
        return slug.Length == 0 ? fallback : slug;
    }
}
