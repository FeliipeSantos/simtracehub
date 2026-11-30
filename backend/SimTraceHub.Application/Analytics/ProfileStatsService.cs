using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;

namespace SimTraceHub.Application.Analytics;

/// <summary>One favourite (game, track or car), ranked by time on track.</summary>
public sealed record FavoriteItemDto(string Code, string Name, string? Simulator, long DriveTimeMs, int Laps);

public sealed record FavoritesDto(IReadOnlyList<FavoriteItemDto> Games, IReadOnlyList<FavoriteItemDto> Tracks, IReadOnlyList<FavoriteItemDto> Cars);

/// <summary>Driver profile: totals and the top 10 games, tracks and cars, for all time or the last 3 months.</summary>
public sealed record ProfileStatsDto(
    string Period,
    DateTime MemberSince,
    /// <summary>Time on track: sum of the timed laps.</summary>
    long DriveTimeMs,
    /// <summary>Timed laps (laps with telemetry and a lap time).</summary>
    int Laps,
    int ValidLaps,
    double CleanRate,
    int Sessions,
    FavoritesDto Favorites);

public sealed class ProfileStatsService(IAppDbContext db, TimeProvider clock)
{
    private sealed record LapRow(long Time, bool IsValid, string SimCode, string SimName, string TrackCode, string TrackName,
        string CarCode, string CarName);

    public const int TopCount = 10;

    public async Task<ProfileStatsDto> GetAsync(Guid userId, string? period, CancellationToken ct)
    {
        var recent = string.Equals(period, "3m", StringComparison.OrdinalIgnoreCase);
        var since = recent ? clock.GetUtcNow().UtcDateTime.AddMonths(-3) : DateTime.MinValue;

        var memberSince = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.CreatedAt).FirstOrDefaultAsync(ct);
        var laps = await db.Laps.AsNoTracking()
            .Where(l => l.UserId == userId && l.LapTimeMs > 0 && l.Session!.StartedAt >= since)
            .Select(l => new LapRow(
                (long)l.LapTimeMs!.Value, l.IsValid,
                l.Session!.Simulator!.Code, l.Session.Simulator.Name,
                l.Session.Track!.Code, l.Session.Track.Name,
                l.Session.Car!.Code, l.Session.Car.Name))
            .ToListAsync(ct);
        var sessions = await db.Sessions.AsNoTracking().CountAsync(s => s.UserId == userId && s.StartedAt >= since, ct);

        static IReadOnlyList<FavoriteItemDto> Top(IEnumerable<IGrouping<(string Code, string Name, string? Sim), LapRow>> groups) =>
            groups
                .Select(g => new FavoriteItemDto(g.Key.Code, g.Key.Name, g.Key.Sim, g.Sum(x => x.Time), g.Count()))
                .OrderByDescending(x => x.DriveTimeMs).ThenByDescending(x => x.Laps)
                .Take(TopCount)
                .ToList();

        var favorites = new FavoritesDto(
            Top(laps.GroupBy(x => (x.SimCode, x.SimName, (string?)null))),
            Top(laps.GroupBy(x => (x.TrackCode, x.TrackName, (string?)x.SimCode))),
            Top(laps.GroupBy(x => (x.CarCode, x.CarName, (string?)x.SimCode))));

        var valid = laps.Count(l => l.IsValid);
        return new ProfileStatsDto(recent ? "3m" : "all", memberSince, laps.Sum(l => l.Time), laps.Count, valid,
            laps.Count == 0 ? 0 : Math.Round(valid * 100.0 / laps.Count, 1), sessions, favorites);
    }
}
