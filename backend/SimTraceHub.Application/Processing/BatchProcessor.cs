using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Ingestion;
using SimTraceHub.Domain.Sessions;

namespace SimTraceHub.Application.Processing;

/// <summary>
/// Post-processing of persisted batches, run by SimTraceHub.Worker: recomputes lap indicators (LapResults)
/// and session aggregates for the sessions touched by each batch. Idempotent: running it twice gives the same result.
/// </summary>
public sealed class BatchProcessor(IAppDbContext db, IBatchClaimer claimer, LapTelemetryPacker packer, TimeProvider clock,
    ILogger<BatchProcessor> logger)
{
    public static readonly TimeSpan StaleClaim = TimeSpan.FromMinutes(10);

    /// <returns>Number of batches handled (processed or failed).</returns>
    public async Task<int> ProcessPendingAsync(int maxBatches, CancellationToken ct)
    {
        var ids = await claimer.ClaimPendingAsync(maxBatches, StaleClaim, ct);
        foreach (var id in ids)
        {
            var batch = await db.IngestionBatches.FirstAsync(b => b.Id == id, ct);
            try
            {
                await RecomputeSessionAsync(batch.SessionId, ct);
                batch.MarkProcessed(clock.GetUtcNow().UtcDateTime);
                await db.SaveChangesAsync(ct);
                await PackAsync(batch.SessionId, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Processing failed for batch {BatchId} (attempt {Attempt})", batch.ClientBatchId, batch.Attempts + 1);
                batch.MarkAttemptFailed(ex.Message);
                await db.SaveChangesAsync(ct);
            }
        }
        return ids.Count;
    }

    /// <summary>Packs the session's finished laps. A failure here never fails the batch: the next run retries.</summary>
    private async Task PackAsync(Guid sessionId, CancellationToken ct)
    {
        try
        {
            await packer.PackSessionAsync(sessionId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Packing telemetry failed for session {SessionId}", sessionId);
            db.ChangeTracker.Clear();
        }
    }

    public async Task RecomputeSessionAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await db.Sessions.FirstAsync(s => s.Id == sessionId, ct);
        var laps = await db.Laps.Include(l => l.Result).Where(l => l.SessionId == sessionId).ToListAsync(ct);

        var stats = await db.TelemetrySamples
            .Where(s => s.SessionId == sessionId)
            .GroupBy(s => s.LapNumber)
            .Select(g => new
            {
                LapNumber = g.Key,
                Count = g.Count(),
                MaxSpeed = g.Max(s => s.SpeedKph),
                AvgSpeed = g.Average(s => s.SpeedKph),
                ThrottleSamples = g.Count(s => s.Throttle != null),
                FullThrottle = g.Count(s => s.Throttle >= 0.98f),
                BrakeSamples = g.Count(s => s.Brake != null),
                Braking = g.Count(s => s.Brake >= 0.05f),
            })
            .ToDictionaryAsync(x => x.LapNumber, ct);

        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var lap in laps)
        {
            if (!stats.TryGetValue(lap.LapNumber, out var st)) continue;
            var result = lap.Result;
            if (result is null)
            {
                result = LapResult.For(lap.Id, lap.UserId);
                db.LapResults.Add(result);
            }
            result.Update(
                st.Count,
                st.MaxSpeed,
                st.AvgSpeed is null ? null : (float)st.AvgSpeed.Value,
                st.ThrottleSamples == 0 ? null : st.FullThrottle / (float)st.ThrottleSamples,
                st.BrakeSamples == 0 ? null : st.Braking / (float)st.BrakeSamples,
                now);
        }

        var timed = laps.Where(l => l.LapTimeMs is > 0).ToList();
        var best = timed.Where(l => l.IsValid).Select(l => l.LapTimeMs).Min();
        session.ApplyLapSummary(timed.Count, best);
    }
}
