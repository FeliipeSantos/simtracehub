using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Telemetry;

/// <summary>
/// Reads telemetry samples whether they are packed (finished laps) or still raw (the lap being driven, or late
/// samples not packed yet). Callers get plain ordered <see cref="TelemetrySample"/> lists either way.
/// </summary>
public sealed class LapTelemetryReader(IAppDbContext db)
{
    public async Task<List<TelemetrySample>> ReadLapAsync(Guid sessionId, int lapNumber, CancellationToken ct)
    {
        var packed = await db.PackedLapTelemetry.AsNoTracking()
            .Where(p => p.SessionId == sessionId && p.LapNumber == lapNumber)
            .Select(p => p.Data).FirstOrDefaultAsync(ct);
        var raw = await db.TelemetrySamples.AsNoTracking()
            .Where(s => s.SessionId == sessionId && s.LapNumber == lapNumber)
            .OrderBy(s => s.Time).ToListAsync(ct);
        return packed is null ? raw : Merge(LapTelemetryCodec.Decode(packed, sessionId), raw);
    }

    /// <summary>Samples with from &lt;= time &lt; to, across laps.</summary>
    public async Task<List<TelemetrySample>> ReadWindowAsync(Guid sessionId, DateTime from, DateTime to, CancellationToken ct)
    {
        var blobs = await db.PackedLapTelemetry.AsNoTracking()
            .Where(p => p.SessionId == sessionId && p.StartTime < to && p.EndTime >= from)
            .Select(p => p.Data).ToListAsync(ct);
        var raw = await db.TelemetrySamples.AsNoTracking()
            .Where(s => s.SessionId == sessionId && s.Time >= from && s.Time < to)
            .OrderBy(s => s.Time).ToListAsync(ct);
        if (blobs.Count == 0) return raw;
        var packed = blobs.SelectMany(b => LapTelemetryCodec.Decode(b, sessionId)).Where(s => s.Time >= from && s.Time < to);
        return Merge(packed, raw);
    }

    /// <summary>Union ordered by time; a raw sample wins over a packed one with the same time (same primary key).</summary>
    internal static List<TelemetrySample> Merge(IEnumerable<TelemetrySample> packed, IEnumerable<TelemetrySample> raw)
    {
        var byTime = new SortedDictionary<DateTime, TelemetrySample>();
        foreach (var s in packed) byTime[s.Time] = s;
        foreach (var s in raw) byTime[s.Time] = s;
        return byTime.Values.ToList();
    }
}
