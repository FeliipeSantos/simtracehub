using System.IO.Compression;
using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Telemetry;

public sealed record TelemetryQuery(int? Lap, DateTime? From, DateTime? To, string? Channels, int MaxPoints = 2000);

/// <summary>Column-oriented series: Time[i] pairs with Channels[name][i]. Compact for charts.</summary>
public sealed record TelemetrySeriesDto(
    Guid SessionId,
    int? Lap,
    int TotalSamples,
    int ReturnedSamples,
    IReadOnlyList<DateTime> Time,
    IReadOnlyList<int> LapNumber,
    IReadOnlyDictionary<string, IReadOnlyList<float?>> Channels);

/// <summary>Packed lap telemetry (gzip, see <see cref="LapTelemetryCodec"/>).</summary>
public sealed record PackedLapDto(int Samples, byte[] Data);

public sealed class TelemetryQueryService(IAppDbContext db, LapTelemetryReader reader)
{
    public const int MaxPointsLimit = 10_000;
    /// <summary>Without a lap filter, a time window is required and capped to keep responses bounded.</summary>
    public static readonly TimeSpan MaxWindow = TimeSpan.FromMinutes(30);

    public async Task<TelemetrySeriesDto> GetAsync(Guid userId, Guid sessionId, TelemetryQuery query, CancellationToken ct)
    {
        var session = await db.Sessions.AsNoTracking().Where(s => s.Id == sessionId && s.UserId == userId)
                          .Select(s => new { s.Id, s.StartedAt }).FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException("Session");

        var channels = ParseChannels(query.Channels);
        var maxPoints = Math.Clamp(query.MaxPoints, 10, MaxPointsLimit);

        List<TelemetrySample> rows;
        if (query.Lap is not null)
        {
            rows = await reader.ReadLapAsync(session.Id, query.Lap.Value, ct);
            rows = await TrimToTimedLapAsync(session.Id, query.Lap.Value, rows, ct);
        }
        else
        {
            var from = (query.From ?? session.StartedAt).ToUniversalTime();
            var to = (query.To ?? from.Add(MaxWindow)).ToUniversalTime();
            if (to <= from || to - from > MaxWindow)
                throw ValidationException.Single("to", $"Without 'lap', the window must be positive and at most {MaxWindow.TotalMinutes} minutes.");
            rows = await reader.ReadWindowAsync(session.Id, from, to, ct);
        }
        var stride = rows.Count <= maxPoints ? 1 : (int)Math.Ceiling(rows.Count / (double)maxPoints);
        var picked = stride == 1 ? rows : rows.Where((_, i) => i % stride == 0).ToList();

        var series = channels.ToDictionary(
            c => c,
            c => (IReadOnlyList<float?>)picked.Select(s => TelemetryChannels.Read(s, c)).ToList());

        return new TelemetrySeriesDto(session.Id, query.Lap, rows.Count, picked.Count, picked.Select(s => s.Time).ToList(),
            picked.Select(s => s.LapNumber).ToList(), series);
    }

    /// <summary>
    /// Every sample of one lap (trimmed to the timed part) in the compact packed format, for the browser to decode.
    /// A few kilobytes per lap instead of a large JSON document.
    /// </summary>
    public async Task<PackedLapDto> GetPackedLapAsync(Guid userId, Guid sessionId, int lap, CancellationToken ct)
    {
        var exists = await db.Sessions.AsNoTracking().AnyAsync(s => s.Id == sessionId && s.UserId == userId, ct);
        if (!exists) throw new NotFoundException("Session");
        var rows = await reader.ReadLapAsync(sessionId, lap, ct);
        rows = await TrimToTimedLapAsync(sessionId, lap, rows, ct);
        return new PackedLapDto(rows.Count, LapTelemetryCodec.Encode(rows, lap, CompressionLevel.Fastest));
    }

    /// <summary>
    /// Some games only start timing at the first line crossing, so the samples of a timed lap can also hold the
    /// pit exit and out lap. When the recorded span is clearly longer than the lap time, keep only the timed part
    /// (the last lap-time window before the line).
    /// </summary>
    private async Task<List<TelemetrySample>> TrimToTimedLapAsync(Guid sessionId, int lap, List<TelemetrySample> rows, CancellationToken ct)
    {
        if (rows.Count < 2) return rows;
        var lapTimeMs = await db.Laps.AsNoTracking().Where(l => l.SessionId == sessionId && l.LapNumber == lap)
            .Select(l => l.LapTimeMs).FirstOrDefaultAsync(ct);
        return TrimToLapTime(rows, lapTimeMs);
    }

    private static readonly TimeSpan PauseGap = TimeSpan.FromSeconds(2);

    internal static List<TelemetrySample> TrimToLapTime(List<TelemetrySample> rows, int? lapTimeMs)
    {
        if (lapTimeMs is not > 0 || rows.Count < 2) return rows;
        var lapTime = TimeSpan.FromMilliseconds(lapTimeMs.Value);
        // Driven time only: nothing is recorded while the game is paused, so a pause is a hole between two samples.
        // Counting it would cut the beginning of the lap.
        var driven = TimeSpan.Zero;
        var start = 0;
        for (var i = rows.Count - 1; i > 0; i--)
        {
            var step = rows[i].Time - rows[i - 1].Time;
            if (step > PauseGap) step = TimeSpan.Zero;
            if (driven <= lapTime && driven + step > lapTime) start = i;
            driven += step;
        }
        return driven <= lapTime + TimeSpan.FromSeconds(2) ? rows : rows.GetRange(start, rows.Count - start);
    }

    internal static IReadOnlyList<string> ParseChannels(string? channels)
    {
        if (string.IsNullOrWhiteSpace(channels))
            return [TelemetryChannels.Distance, TelemetryChannels.Speed, TelemetryChannels.Throttle, TelemetryChannels.Brake,
                TelemetryChannels.Gear, TelemetryChannels.Rpm];

        var requested = channels.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        var unknown = requested.Where(c => !TelemetryChannels.All.Contains(c)).ToList();
        if (unknown.Count > 0)
            throw ValidationException.Single("channels",
                $"Unknown channels: {string.Join(", ", unknown)}. Available: {string.Join(", ", TelemetryChannels.All)}.");
        return requested;
    }
}
