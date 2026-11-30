using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Catalog;
using SimTraceHub.Domain.Sessions;

namespace SimTraceHub.Application.Ingestion;

/// <summary>Structural and range validation of a v1 batch. Reports at most <see cref="MaxReportedErrors"/> sample errors.</summary>
internal static class IngestionValidator
{
    private const int MaxReportedErrors = 20;

    public static void Validate(TelemetryBatchV1 batch, IngestionOptions options, DateTime utcNow)
    {
        var v = new Validator();
        v.Require(batch.BatchId != Guid.Empty, "batchId", "batchId is required.");
        v.Require(batch.Session is not null, "session", "session is required.");

        if (batch.Session is { } s)
        {
            v.Require(!string.IsNullOrWhiteSpace(s.ClientSessionId) && s.ClientSessionId.Length <= RaceSession.ClientSessionIdMaxLength,
                "session.clientSessionId", "clientSessionId is required (max 128 characters).");
            v.Require(IsCode(s.Simulator), "session.simulator", "simulator code is required (max 64 characters).");
            v.Require(IsCode(s.Track), "session.track", "track code is required (max 64 characters).");
            v.Require(IsCode(s.Car), "session.car", "car code is required (max 64 characters).");
            v.Require(s.StartedAt.Year >= 2000, "session.startedAt", "startedAt is required.");
        }

        var samples = batch.Samples ?? [];
        var laps = batch.Laps ?? [];
        v.Require(samples.Count > 0 || laps.Count > 0 || batch.SessionCompleted, "samples", "Batch has no samples or laps.");
        v.Require(samples.Count <= options.MaxSamplesPerBatch, "samples", $"At most {options.MaxSamplesPerBatch} samples per batch.");
        v.Require(laps.Count <= options.MaxLapsPerBatch, "laps", $"At most {options.MaxLapsPerBatch} laps per batch.");

        var maxTime = utcNow.AddMinutes(options.MaxFutureSkewMinutes);
        var reported = 0;
        for (var i = 0; i < samples.Count && reported < MaxReportedErrors; i++)
        {
            var e = SampleError(samples[i], maxTime, options);
            if (e is null) continue;
            v.Require(false, $"samples[{i}]", e);
            reported++;
        }

        var lapNumbers = new HashSet<int>();
        for (var i = 0; i < laps.Count; i++)
        {
            var lap = laps[i];
            v.Require(lap.LapNumber >= 0, $"laps[{i}].lapNumber", "lapNumber must be >= 0.");
            v.Require(lapNumbers.Add(lap.LapNumber), $"laps[{i}].lapNumber", "Duplicate lapNumber in batch.");
            v.Require(lap.LapTimeMs is null or >= 0 and < 3_600_000, $"laps[{i}].lapTimeMs", "lapTimeMs out of range.");
            v.Require(lap.SectorTimesMs is null || (lap.SectorTimesMs.Length <= Lap.MaxSectors && lap.SectorTimesMs.All(t => t >= 0)),
                $"laps[{i}].sectorTimesMs", $"At most {Lap.MaxSectors} non-negative sector times.");
            v.Require(lap.TrackCondition is null || Lap.TrackConditions.Contains(lap.TrackCondition.Trim().ToLowerInvariant()),
                $"laps[{i}].trackCondition", "trackCondition must be 'dry' or 'wet'.");
            v.Require(lap.Kind is null || Lap.Kinds.Contains(lap.Kind), $"laps[{i}].kind", $"kind must be one of: {string.Join(", ", Lap.Kinds)}.");
            v.Require(lap.TyreCompound is null || lap.TyreCompound.Trim().Length <= Lap.MaxCompoundLength,
                $"laps[{i}].tyreCompound", $"tyreCompound must be at most {Lap.MaxCompoundLength} characters.");
            v.Require(lap.AirTempC is null || (float.IsFinite(lap.AirTempC.Value) && lap.AirTempC is >= -50 and <= 100),
                $"laps[{i}].airTempC", "airTempC must be between -50 and 100.");
            v.Require(lap.TrackTempC is null || (float.IsFinite(lap.TrackTempC.Value) && lap.TrackTempC is >= -50 and <= 100),
                $"laps[{i}].trackTempC", "trackTempC must be between -50 and 100.");
        }

        v.ThrowIfInvalid();
    }

    private static string? SampleError(BatchSampleV1 s, DateTime maxTime, IngestionOptions options)
    {
        if (s.T.Year < 2000) return "t (timestamp) is required.";
        if (s.T.UtcDateTime > maxTime) return "t is in the future.";
        if (s.Lap < 0) return "lap must be >= 0.";
        if (s.Speed is < 0 or > 1000) return "speed out of range (0..1000 km/h).";
        if (s.Throttle is < 0 or > 1) return "throttle out of range (0..1).";
        if (s.Brake is < 0 or > 1) return "brake out of range (0..1).";
        if (s.Rpm is < 0 or > 30000) return "rpm out of range.";
        if (s.Gear is < -1 or > 15) return "gear out of range (-1..15).";
        if (s.Distance is < 0) return "distance must be >= 0.";
        if (s.Extra is { } extra)
        {
            if (extra.Count > options.MaxExtraChannels) return $"At most {options.MaxExtraChannels} extra channels.";
            if (extra.Keys.Any(k => k.Length is 0 or > 40)) return "extra channel names must have 1..40 characters.";
            if (extra.Values.Any(x => double.IsNaN(x) || double.IsInfinity(x))) return "extra values must be finite numbers.";
        }
        return null;
    }

    private static bool IsCode(string? code) => !string.IsNullOrWhiteSpace(code) && code.Trim().Length <= CatalogCode.MaxLength;
}
