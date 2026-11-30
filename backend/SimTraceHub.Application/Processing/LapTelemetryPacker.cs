using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Telemetry;
using SimTraceHub.Domain.Sessions;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Processing;

/// <summary>
/// Moves the raw samples of finished laps into one compressed blob per lap (<see cref="PackedLapTelemetry"/>) and
/// deletes the raw rows. A lap is finished when the car is already on a later lap, or when nothing arrived for it for
/// <see cref="QuietPeriod"/>. Late samples for a packed lap are merged into its blob on the next run, so packing is
/// idempotent and never loses data. Lap indicators are recomputed from the whole lap at the same time.
/// </summary>
public sealed class LapTelemetryPacker(IAppDbContext db, TimeProvider clock, ILogger<LapTelemetryPacker> logger)
{
    public static readonly TimeSpan QuietPeriod = TimeSpan.FromMinutes(10);

    /// <returns>Number of laps packed.</returns>
    public async Task<int> PackSessionAsync(Guid sessionId, CancellationToken ct)
    {
        var rawLaps = await db.TelemetrySamples.AsNoTracking()
            .Where(s => s.SessionId == sessionId)
            .GroupBy(s => s.LapNumber)
            .Select(g => new { LapNumber = g.Key, Last = g.Max(s => s.Time) })
            .ToListAsync(ct);
        if (rawLaps.Count == 0) return 0;

        var packedMax = await db.PackedLapTelemetry.Where(p => p.SessionId == sessionId).Select(p => (int?)p.LapNumber).MaxAsync(ct);
        var currentLap = Math.Max(rawLaps.Max(l => l.LapNumber), packedMax ?? int.MinValue);
        var quietBefore = clock.GetUtcNow().UtcDateTime - QuietPeriod;

        var packed = 0;
        foreach (var lap in rawLaps.Where(l => l.LapNumber < currentLap || l.Last < quietBefore).OrderBy(l => l.LapNumber))
        {
            await PackLapAsync(sessionId, lap.LapNumber, ct);
            packed++;
        }
        return packed;
    }

    /// <summary>Packs sessions that have finished laps still stored raw (sessions that stopped receiving batches).</summary>
    public async Task<int> PackStaleAsync(int maxSessions, CancellationToken ct)
    {
        var quietBefore = clock.GetUtcNow().UtcDateTime - QuietPeriod;
        var sessions = await db.TelemetrySamples.AsNoTracking()
            .Where(s => s.Time < quietBefore)
            .Select(s => s.SessionId).Distinct().Take(maxSessions).ToListAsync(ct);
        var laps = 0;
        foreach (var id in sessions) laps += await PackSessionAsync(id, ct);
        return laps;
    }

    private async Task PackLapAsync(Guid sessionId, int lapNumber, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var raw = await db.TelemetrySamples.AsNoTracking()
            .Where(s => s.SessionId == sessionId && s.LapNumber == lapNumber)
            .OrderBy(s => s.Time).ToListAsync(ct);
        var existing = await db.PackedLapTelemetry.FirstOrDefaultAsync(p => p.SessionId == sessionId && p.LapNumber == lapNumber, ct);
        var samples = existing is null ? raw : LapTelemetryReader.Merge(LapTelemetryCodec.Decode(existing.Data, sessionId), raw);
        if (samples.Count == 0) return;

        var data = LapTelemetryCodec.Encode(samples, lapNumber, CompressionLevel.SmallestSize);
        if (existing is null)
        {
            existing = new PackedLapTelemetry { SessionId = sessionId, LapNumber = lapNumber };
            db.PackedLapTelemetry.Add(existing);
        }
        existing.SampleCount = samples.Count;
        existing.StartTime = samples[0].Time;
        existing.EndTime = samples[^1].Time;
        existing.Format = LapTelemetryCodec.Format;
        existing.Data = data;
        existing.PackedAt = clock.GetUtcNow().UtcDateTime;

        await UpdateLapResultAsync(sessionId, lapNumber, samples, ct);
        await db.SaveChangesAsync(ct);

        // Delete exactly the rows that went into the blob (rows arriving meanwhile stay raw for the next run).
        var times = raw.Select(s => s.Time).ToArray();
        if (times.Length > 0)
            await db.TelemetrySamples.Where(s => s.SessionId == sessionId && s.LapNumber == lapNumber && times.Contains(s.Time))
                .ExecuteDeleteAsync(ct);

        await tx.CommitAsync(ct);
        logger.LogDebug("Packed lap {Lap} of session {SessionId}: {Samples} samples into {Bytes} bytes",
            lapNumber, sessionId, samples.Count, data.Length);
    }

    private async Task UpdateLapResultAsync(Guid sessionId, int lapNumber, List<TelemetrySample> samples, CancellationToken ct)
    {
        var lap = await db.Laps.Include(l => l.Result).FirstOrDefaultAsync(l => l.SessionId == sessionId && l.LapNumber == lapNumber, ct);
        if (lap is null) return;
        var result = lap.Result;
        if (result is null)
        {
            result = LapResult.For(lap.Id, lap.UserId);
            db.LapResults.Add(result);
        }
        var stats = LapStats.From(samples);
        result.Update(stats.Count, stats.MaxSpeed, stats.AvgSpeed, stats.FullThrottleRatio, stats.BrakingRatio, clock.GetUtcNow().UtcDateTime);
    }
}

/// <summary>Lap indicators computed from a lap's samples (same rules as the SQL aggregation in BatchProcessor).</summary>
public sealed record LapStats(int Count, float? MaxSpeed, float? AvgSpeed, float? FullThrottleRatio, float? BrakingRatio)
{
    public static LapStats From(IReadOnlyCollection<TelemetrySample> samples)
    {
        var speeds = samples.Where(s => s.SpeedKph is not null).Select(s => s.SpeedKph!.Value).ToList();
        var throttle = samples.Where(s => s.Throttle is not null).ToList();
        var brake = samples.Where(s => s.Brake is not null).ToList();
        return new LapStats(
            samples.Count,
            speeds.Count == 0 ? null : speeds.Max(),
            speeds.Count == 0 ? null : (float)speeds.Average(v => (double)v),
            throttle.Count == 0 ? null : throttle.Count(s => s.Throttle >= 0.98f) / (float)throttle.Count,
            brake.Count == 0 ? null : brake.Count(s => s.Brake >= 0.05f) / (float)brake.Count);
    }
}
