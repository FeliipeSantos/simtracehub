using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Telemetry;
using SimTraceHub.Domain.Telemetry;

namespace SimTraceHub.Application.Comparison;

public sealed record ComparedLapDto(Guid LapId, Guid SessionId, int LapNumber, int? LapTimeMs, bool IsValid, string Track, string Car,
    DateTime SessionStartedAt, int[] SectorTimesMs, int? DeltaToReferenceMs);

public sealed record LapTraceDto(Guid LapId, IReadOnlyList<float> X, IReadOnlyDictionary<string, IReadOnlyList<float?>> Channels);

/// <summary>
/// Laps aligned on a common X axis: track distance (metres) when every lap has it, otherwise normalised lap time (0..1).
/// The first lap is the reference for deltas.
/// </summary>
public sealed record LapComparisonDto(string Axis, IReadOnlyList<ComparedLapDto> Laps, IReadOnlyList<LapTraceDto> Traces,
    IReadOnlyList<int?> SectorDeltasMs);

/// <summary>
/// Lap comparison. Currently restricted to the caller's own laps; comparing against other drivers needs a sharing model
/// (see docs/architecture.md, "Pendências").
/// </summary>
public sealed class ComparisonService(IAppDbContext db, LapTelemetryReader reader)
{
    public const int MaxLaps = 4;

    public async Task<LapComparisonDto> CompareAsync(Guid userId, IReadOnlyList<Guid> lapIds, string? channels, int points,
        CancellationToken ct)
    {
        var ids = lapIds.Distinct().ToList();
        if (ids.Count is < 2 or > MaxLaps) throw ValidationException.Single("lapIds", $"Select between 2 and {MaxLaps} laps.");
        var channelList = TelemetryQueryService.ParseChannels(channels).Where(c => c != TelemetryChannels.Distance).ToList();
        points = Math.Clamp(points, 50, 2000);

        var laps = await db.Laps.AsNoTracking()
            .Where(l => l.UserId == userId && ids.Contains(l.Id))
            .Select(l => new
            {
                l.Id, l.SessionId, l.LapNumber, l.LapTimeMs, l.IsValid, l.SectorTimesMs,
                Track = l.Session!.Track!.Code, Car = l.Session.Car!.Code, l.Session.StartedAt,
            })
            .ToListAsync(ct);
        if (laps.Count != ids.Count) throw new NotFoundException("Lap");

        var ordered = ids.Select(id => laps.First(l => l.Id == id)).ToList();
        var samples = new Dictionary<Guid, List<TelemetrySample>>();
        foreach (var lap in ordered)
        {
            samples[lap.Id] = await reader.ReadLapAsync(lap.SessionId, lap.LapNumber, ct);
        }

        var byDistance = samples.Values.All(list => list.Count > 1 && list.All(s => s.DistanceMeters is not null));
        var traces = ordered.Select(l => BuildTrace(l.Id, samples[l.Id], channelList, byDistance, points)).ToList();

        var reference = ordered[0];
        var compared = ordered.Select(l => new ComparedLapDto(l.Id, l.SessionId, l.LapNumber, l.LapTimeMs, l.IsValid, l.Track, l.Car,
            l.StartedAt, l.SectorTimesMs, l.LapTimeMs - reference.LapTimeMs)).ToList();

        var sectorCount = ordered.Max(l => l.SectorTimesMs.Length);
        var sectorDeltas = ordered.Count == 2
            ? Enumerable.Range(0, sectorCount).Select(i =>
                    ordered[1].SectorTimesMs.Length > i && reference.SectorTimesMs.Length > i
                        ? ordered[1].SectorTimesMs[i] - reference.SectorTimesMs[i]
                        : (int?)null)
                .ToList()
            : [];

        return new LapComparisonDto(byDistance ? "distance" : "time", compared, traces, sectorDeltas);
    }

    /// <summary>Resamples a lap onto <paramref name="points"/> evenly spaced X positions (nearest previous sample).</summary>
    internal static LapTraceDto BuildTrace(Guid lapId, List<TelemetrySample> samples, IReadOnlyList<string> channels, bool byDistance,
        int points)
    {
        if (samples.Count == 0)
            return new LapTraceDto(lapId, [], channels.ToDictionary(c => c, _ => (IReadOnlyList<float?>)[]));

        var t0 = samples[0].Time;
        var tEnd = samples[^1].Time;
        var span = Math.Max(1, (tEnd - t0).TotalMilliseconds);
        float XOf(TelemetrySample s) => byDistance ? s.DistanceMeters!.Value : (float)((s.Time - t0).TotalMilliseconds / span);

        var xs = samples.Select(XOf).ToArray();
        var max = xs.Max();
        var grid = Enumerable.Range(0, points).Select(i => max * i / (points - 1)).ToArray();

        var idx = new int[points];
        var j = 0;
        for (var i = 0; i < points; i++)
        {
            while (j + 1 < xs.Length && xs[j + 1] <= grid[i]) j++;
            idx[i] = j;
        }

        var series = channels.ToDictionary(c => c,
            c => (IReadOnlyList<float?>)idx.Select(k => TelemetryChannels.Read(samples[k], c)).ToList());
        return new LapTraceDto(lapId, grid, series);
    }
}
