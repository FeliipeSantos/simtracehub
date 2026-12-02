using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Domain.Sessions;

namespace SimTraceHub.Application.Analytics;

/// <summary>A track + car the driver has timed laps with.</summary>
public sealed record ProgressComboDto(
    CatalogRefDto Simulator,
    CatalogRefDto Track,
    CatalogRefDto Car,
    int Sessions,
    int? BestLapMs,
    DateTime LastSessionAt);

/// <summary>
/// One session of the evolution. Pace and consistency are computed as on the session page
/// (<see cref="AnalyticsService.GetSessionAsync"/>), so the numbers match.
/// </summary>
public sealed record ProgressSessionDto(
    Guid SessionId,
    DateTime StartedAt,
    string? SessionType,
    int TimedLaps,
    int ValidLaps,
    int? BestLapMs,
    /// <summary>Number of that lap in the session (its telemetry is what the corner evolution compares).</summary>
    int? BestLapNumber,
    int PaceLaps,
    int? PaceAverageMs,
    double? ConsistencyStdDevMs,
    /// <summary>Sum of the best clean sectors of the session.</summary>
    int? OptimalLapMs,
    /// <summary>Best clean time of each sector in this session (null when no clean lap has it).</summary>
    IReadOnlyList<int?> SectorBestMs,
    /// <summary>"dry", "wet", "mixed" or null (not reported by the game).</summary>
    string? TrackCondition,
    /// <summary>The best lap of this session beat every earlier session: it was a personal record when it was set.</summary>
    bool IsRecord);

public sealed record ProgressDto(CatalogRefDto Simulator, CatalogRefDto Track, CatalogRefDto Car, IReadOnlyList<ProgressSessionDto> Sessions);

/// <summary>Evolution of a driver on a track with a car, session after session. Only the driver's own laps.</summary>
public sealed class ProgressService(IAppDbContext db)
{
    public async Task<IReadOnlyList<ProgressComboDto>> CombosAsync(Guid userId, CancellationToken ct)
    {
        var rows = await db.Sessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.Laps.Any(l => l.LapTimeMs > 0))
            .Select(s => new
            {
                s.StartedAt,
                Best = s.Laps.Where(l => l.IsValid && l.LapTimeMs > 0).Min(l => l.LapTimeMs),
                Sim = new { s.SimulatorId, s.Simulator!.Code, s.Simulator.Name },
                Track = new { s.TrackId, s.Track!.Code, s.Track.Name },
                Car = new { s.CarId, s.Car!.Code, s.Car.Name },
            })
            .ToListAsync(ct);

        return rows
            .GroupBy(r => (r.Track.TrackId, r.Car.CarId))
            .Select(g =>
            {
                var f = g.First();
                return new ProgressComboDto(
                    new CatalogRefDto(f.Sim.SimulatorId, f.Sim.Code, f.Sim.Name),
                    new CatalogRefDto(f.Track.TrackId, f.Track.Code, f.Track.Name),
                    new CatalogRefDto(f.Car.CarId, f.Car.Code, f.Car.Name),
                    g.Count(),
                    g.Min(r => r.Best),
                    g.Max(r => r.StartedAt));
            })
            // The most driven first; the most recent breaks a tie.
            .OrderByDescending(c => c.Sessions).ThenByDescending(c => c.LastSessionAt)
            .ToList();
    }

    public async Task<ProgressDto> GetAsync(Guid userId, Guid trackId, Guid carId, CancellationToken ct)
    {
        var sessions = await db.Sessions.AsNoTracking()
            .Where(s => s.UserId == userId && s.TrackId == trackId && s.CarId == carId)
            .OrderBy(s => s.StartedAt)
            .Select(s => new
            {
                s.Id,
                s.StartedAt,
                s.SessionType,
                Sim = new { s.SimulatorId, s.Simulator!.Code, s.Simulator.Name },
                Track = new { s.TrackId, s.Track!.Code, s.Track.Name },
                Car = new { s.CarId, s.Car!.Code, s.Car.Name },
                Laps = s.Laps.Where(l => l.LapTimeMs > 0)
                    .Select(l => new LapRow(l.LapNumber, l.LapTimeMs!.Value, l.IsValid, l.Kind, l.SectorTimesMs, l.TrackCondition))
                    .ToList(),
            })
            .ToListAsync(ct);

        var withLaps = sessions.Where(s => s.Laps.Count > 0).ToList();
        if (withLaps.Count == 0) throw new NotFoundException("Progress");

        var f = withLaps[0];
        int? record = null;
        var items = withLaps.Select(s =>
        {
            var point = Summarize(s.Id, s.StartedAt, s.SessionType, s.Laps);
            var isRecord = point.BestLapMs is { } best && (record is null || best < record);
            if (isRecord) record = point.BestLapMs;
            return point with { IsRecord = isRecord };
        }).ToList();

        return new ProgressDto(
            new CatalogRefDto(f.Sim.SimulatorId, f.Sim.Code, f.Sim.Name),
            new CatalogRefDto(f.Track.TrackId, f.Track.Code, f.Track.Name),
            new CatalogRefDto(f.Car.CarId, f.Car.Code, f.Car.Name),
            items);
    }

    internal sealed record LapRow(int Number, int Ms, bool IsValid, string? Kind, int[] Sectors, string? Condition);

    internal static ProgressSessionDto Summarize(Guid id, DateTime startedAt, string? type, IReadOnlyList<LapRow> laps)
    {
        var valid = laps.Where(l => l.IsValid).ToList();
        var bestLap = valid.OrderBy(l => l.Ms).ThenBy(l => l.Number).FirstOrDefault();
        var pace = valid.Where(l => l.Kind is null or Lap.PaceKind).Select(l => l.Ms).ToList();

        var sectorCount = valid.Select(l => l.Sectors.Length).DefaultIfEmpty(0).Max();
        var sectorBest = Enumerable.Range(0, sectorCount)
            .Select(i => valid.Where(l => l.Sectors.Length > i && l.Sectors[i] > 0).Select(l => (int?)l.Sectors[i]).Min())
            .ToList();
        int? optimal = sectorBest.Count > 0 && sectorBest.All(v => v is not null) ? sectorBest.Sum(v => v!.Value) : null;

        var conditions = laps.Select(l => l.Condition).Where(c => c is not null).Distinct().ToList();
        var condition = conditions.Count switch { 0 => null, 1 => conditions[0], _ => "mixed" };

        return new ProgressSessionDto(id, startedAt, type, laps.Count, valid.Count,
            bestLap?.Ms,
            bestLap?.Number,
            pace.Count,
            pace.Count > 0 ? (int)pace.Average() : null,
            AnalyticsService.StdDev(pace),
            optimal,
            sectorBest,
            condition,
            false);
    }
}
