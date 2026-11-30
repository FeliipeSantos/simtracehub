using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Domain.Catalog;

namespace SimTraceHub.Application.Analytics;

/// <summary>"personal": the signed-in driver's laps. "overall": every driver who shares laps (and the signed-in one).</summary>
public enum LeaderboardMode
{
    Personal,
    Overall,
}

/// <summary>Best lap of a track (first level).</summary>
public sealed record LeaderboardTrackRowDto(
    CatalogRefDto Track,
    int BestLapMs,
    Guid LapId,
    Guid SessionId,
    int LapNumber,
    CatalogRefDto Car,
    string Driver,
    bool IsMine,
    DateTime SetAt,
    /// <summary>Personal mode: personal best minus the overall best with the same car (0 when it is the overall best).</summary>
    int? DiffMs,
    double? DiffPct,
    /// <summary>Personal mode: time driven on the track (sum of the timed laps).</summary>
    long? TrackTimeMs);

/// <summary>Best lap per car on a track (second level).</summary>
public sealed record LeaderboardCarRowDto(
    CatalogRefDto Car,
    int BestLapMs,
    Guid LapId,
    Guid SessionId,
    int LapNumber,
    string Driver,
    bool IsMine,
    DateTime SetAt,
    int? DiffMs,
    double? DiffPct,
    long? TrackTimeMs,
    int? TotalLaps);

/// <summary>A lap in the car ranking (third level): one per driver (overall) or every clean lap of the driver (personal).</summary>
public sealed record LeaderboardLapRowDto(
    int Rank,
    Guid LapId,
    Guid SessionId,
    int LapNumber,
    int LapTimeMs,
    int[] SectorTimesMs,
    string? TrackCondition,
    string? TyreCompound,
    float? AirTempC,
    float? TrackTempC,
    string Driver,
    bool IsMine,
    DateTime SessionStartedAt,
    /// <summary>Overall: gap to the leader. Personal: gap to the personal best.</summary>
    int DiffMs,
    double DiffPct,
    bool IsOverallBest);

public sealed record LeaderboardTracksDto(string Mode, string Simulator, IReadOnlyList<LeaderboardTrackRowDto> Items);

public sealed record LeaderboardCarsDto(string Mode, CatalogRefDto Simulator, CatalogRefDto Track, IReadOnlyList<LeaderboardCarRowDto> Items);

public sealed record LeaderboardLapsDto(string Mode, CatalogRefDto Simulator, CatalogRefDto Track, CatalogRefDto Car, int? OverallBestMs,
    IReadOnlyList<LeaderboardLapRowDto> Items);

/// <summary>
/// Classifications by game → track → car. Only valid (clean) timed laps count. Other drivers appear only while they share
/// their laps (<see cref="Domain.Identity.User.ShareLaps"/>).
/// </summary>
public sealed class LeaderboardsService(IAppDbContext db)
{
    private sealed record Row(
        Guid LapId, Guid SessionId, int LapNumber, Guid UserId, int LapTimeMs, bool IsValid, int[] Sectors, string? Condition,
        string? Compound, float? AirTempC, float? TrackTempC, DateTime SetAt, DateTime SessionStartedAt, DateTime CreatedAt,
        Guid SimId, string SimCode, string SimName, Guid TrackId, string TrackCode, string TrackName,
        Guid CarId, string CarCode, string CarName);

    public async Task<LeaderboardTracksDto> TracksAsync(Guid viewerId, LeaderboardMode mode, string simulator, CancellationToken ct)
    {
        var sim = CatalogCode.Normalize(simulator);
        var (personal, overall, names) = await LoadAsync(viewerId, l => l.Session!.Simulator!.Code == sim, ct);
        var source = mode == LeaderboardMode.Personal ? personal : overall;

        var items = source.Where(r => r.IsValid)
            .GroupBy(r => r.TrackId)
            .Select(g =>
            {
                var best = Best(g);
                int? diff = null;
                double? pct = null;
                long? trackTime = null;
                if (mode == LeaderboardMode.Personal)
                {
                    var reference = Best(overall.Where(r => r.IsValid && r.TrackId == g.Key && r.CarId == best.CarId)).LapTimeMs;
                    diff = best.LapTimeMs - reference;
                    pct = Math.Round(best.LapTimeMs * 100.0 / reference, 3);
                    trackTime = personal.Where(r => r.TrackId == g.Key).Sum(r => (long)r.LapTimeMs);
                }
                return new LeaderboardTrackRowDto(Ref(best.TrackId, best.TrackCode, best.TrackName), best.LapTimeMs, best.LapId, best.SessionId,
                    best.LapNumber, Ref(best.CarId, best.CarCode, best.CarName), names[best.UserId], best.UserId == viewerId, best.SetAt,
                    diff, pct, trackTime);
            })
            .OrderBy(r => r.Track.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new LeaderboardTracksDto(ModeName(mode), sim, items);
    }

    public async Task<LeaderboardCarsDto> CarsAsync(Guid viewerId, LeaderboardMode mode, Guid trackId, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().Include(t => t.Simulator).FirstOrDefaultAsync(t => t.Id == trackId, ct)
                    ?? throw new NotFoundException("Track");
        var (personal, overall, names) = await LoadAsync(viewerId, l => l.Session!.TrackId == trackId, ct);
        var source = mode == LeaderboardMode.Personal ? personal : overall;

        var items = source.Where(r => r.IsValid)
            .GroupBy(r => r.CarId)
            .Select(g =>
            {
                var best = Best(g);
                if (mode == LeaderboardMode.Overall)
                    return new LeaderboardCarRowDto(Ref(best.CarId, best.CarCode, best.CarName), best.LapTimeMs, best.LapId, best.SessionId,
                        best.LapNumber, names[best.UserId], best.UserId == viewerId, best.SetAt, null, null, null, null);
                var reference = Best(overall.Where(r => r.IsValid && r.CarId == g.Key)).LapTimeMs;
                var mine = personal.Where(r => r.CarId == g.Key).ToList();
                return new LeaderboardCarRowDto(Ref(best.CarId, best.CarCode, best.CarName), best.LapTimeMs, best.LapId, best.SessionId,
                    best.LapNumber, names[best.UserId], true, best.SetAt, best.LapTimeMs - reference,
                    Math.Round(best.LapTimeMs * 100.0 / reference, 3), mine.Sum(r => (long)r.LapTimeMs), mine.Count);
            })
            .OrderBy(r => r.BestLapMs)
            .ToList();
        return new LeaderboardCarsDto(ModeName(mode), Ref(track.SimulatorId, track.Simulator!.Code, track.Simulator.Name),
            Ref(track.Id, track.Code, track.Name), items);
    }

    public async Task<LeaderboardLapsDto> LapsAsync(Guid viewerId, LeaderboardMode mode, Guid trackId, Guid carId, CancellationToken ct)
    {
        var track = await db.Tracks.AsNoTracking().Include(t => t.Simulator).FirstOrDefaultAsync(t => t.Id == trackId, ct)
                    ?? throw new NotFoundException("Track");
        var car = await db.Cars.AsNoTracking().FirstOrDefaultAsync(c => c.Id == carId, ct) ?? throw new NotFoundException("Car");
        var (personal, overall, names) = await LoadAsync(viewerId, l => l.Session!.TrackId == trackId && l.Session.CarId == carId, ct);

        var overallBest = overall.Where(r => r.IsValid).Select(r => (int?)r.LapTimeMs).Min();
        List<Row> ranked = mode == LeaderboardMode.Overall
            // One line per driver: the driver's best clean lap.
            ? overall.Where(r => r.IsValid).GroupBy(r => r.UserId).Select(Best).OrderBy(r => r.LapTimeMs).ThenBy(r => r.CreatedAt).ToList()
            // Every clean lap of the driver, fastest first.
            : personal.Where(r => r.IsValid).OrderBy(r => r.LapTimeMs).ThenBy(r => r.CreatedAt).ToList();
        var leader = ranked.FirstOrDefault()?.LapTimeMs;

        var items = ranked.Select((r, i) => new LeaderboardLapRowDto(i + 1, r.LapId, r.SessionId, r.LapNumber, r.LapTimeMs, r.Sectors, r.Condition,
                r.Compound, r.AirTempC, r.TrackTempC, names[r.UserId], r.UserId == viewerId, r.SessionStartedAt, r.LapTimeMs - leader!.Value,
                Math.Round(r.LapTimeMs * 100.0 / leader.Value, 3), r.LapTimeMs == overallBest))
            .ToList();
        return new LeaderboardLapsDto(ModeName(mode), Ref(track.SimulatorId, track.Simulator!.Code, track.Simulator.Name),
            Ref(track.Id, track.Code, track.Name), Ref(car.Id, car.Code, car.Name), overallBest, items);
    }

    public static LeaderboardMode ParseMode(string? mode) =>
        string.Equals(mode, "overall", StringComparison.OrdinalIgnoreCase) ? LeaderboardMode.Overall : LeaderboardMode.Personal;

    /// <summary>Timed laps of the viewer (any validity, for track time) and the valid laps visible in the overall mode.</summary>
    private async Task<(List<Row> Personal, List<Row> Overall, Dictionary<Guid, string> Names)> LoadAsync(
        Guid viewerId, System.Linq.Expressions.Expression<Func<Domain.Sessions.Lap, bool>> scope, CancellationToken ct)
    {
        var rows = await db.Laps.AsNoTracking()
            .Where(l => l.LapTimeMs > 0)
            .Where(scope)
            .Where(l => l.UserId == viewerId || (l.IsValid && db.Users.Any(u => u.Id == l.UserId && u.ShareLaps && u.IsActive)))
            .Select(l => new Row(
                l.Id, l.SessionId, l.LapNumber, l.UserId, l.LapTimeMs!.Value, l.IsValid, l.SectorTimesMs, l.TrackCondition, l.TyreCompound,
                l.AirTempC, l.TrackTempC, l.StartedAt ?? l.Session!.StartedAt, l.Session!.StartedAt, l.CreatedAt,
                l.Session.SimulatorId, l.Session.Simulator!.Code, l.Session.Simulator.Name,
                l.Session.TrackId, l.Session.Track!.Code, l.Session.Track.Name,
                l.Session.CarId, l.Session.Car!.Code, l.Session.Car.Name))
            .ToListAsync(ct);

        var userIds = rows.Select(r => r.UserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);
        return (rows.Where(r => r.UserId == viewerId).ToList(), rows.Where(r => r.IsValid).ToList(), names);
    }

    private static Row Best(IEnumerable<Row> rows) => rows.OrderBy(r => r.LapTimeMs).ThenBy(r => r.CreatedAt).First();

    private static CatalogRefDto Ref(Guid id, string code, string name) => new(id, code, name);

    private static string ModeName(LeaderboardMode mode) => mode == LeaderboardMode.Overall ? "overall" : "personal";
}
