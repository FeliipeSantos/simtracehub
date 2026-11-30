using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Domain.Sessions;

namespace SimTraceHub.Application.Analytics;

public sealed record DashboardTotalsDto(int Sessions, int Laps, int ValidLaps, long DriveTimeMs, int Tracks, int Cars);

public sealed record ActivityDayDto(DateOnly Date, int Laps, int ValidLaps, long DriveTimeMs);

public sealed record PersonalBestDto(string Simulator, string Track, string TrackName, string Car, string CarName, int LapTimeMs,
    Guid LapId, Guid SessionId, DateTime SetAt);

public sealed record DashboardDto(
    DashboardTotalsDto Totals,
    DashboardTotalsDto Today,
    IReadOnlyList<ActivityDayDto> Activity,
    IReadOnlyList<SessionSummaryDto> RecentSessions,
    IReadOnlyList<PersonalBestDto> PersonalBests,
    StreakDto Streak,
    /// <summary>Current date in the user time zone (the last entry of Activity).</summary>
    DateOnly LocalDate);

/// <summary>Consecutive days with driving: current run, best run ever, and whether today already counts.</summary>
public sealed record StreakDto(int CurrentDays, int LongestDays, bool DrivenToday);

public sealed record SectorStatDto(int Sector, int? BestMs, int? AverageMs);

public sealed record SessionAnalyticsDto(
    Guid SessionId,
    int TimedLaps,
    int ValidLaps,
    int? BestLapMs,
    int? AverageLapMs,
    /// <summary>Standard deviation of the pace laps (ms). Lower = more consistent.</summary>
    double? ConsistencyStdDevMs,
    /// <summary>Sum of best sectors (theoretical best lap).</summary>
    int? OptimalLapMs,
    float? MaxSpeedKph,
    float? AvgSpeedKph,
    float? FullThrottleRatio,
    float? BrakingRatio,
    IReadOnlyList<SectorStatDto> Sectors,
    IReadOnlyList<LapDeltaDto> Laps,
    /// <summary>User's best valid lap across all sessions with the same simulator, track and car.</summary>
    int? PersonalBestMs,
    Guid? PersonalBestLapId,
    /// <summary>Valid laps that measure pace: not pits, race start or yellow. Unknown kind counts as pace.</summary>
    int PaceLaps,
    /// <summary>Pace laps whose kind the game did not report (they may include pit stops).</summary>
    int UnknownKindLaps,
    int? PaceAverageMs,
    /// <summary>How much slower each lap is than the one before (ms, least squares over the pace laps). Negative = getting faster.</summary>
    double? PaceTrendMsPerLap);

/// <summary>Best valid lap of the user for one simulator + track + car.</summary>
public sealed record LeaderboardEntryDto(
    CatalogRefDto Simulator,
    CatalogRefDto Track,
    CatalogRefDto Car,
    int LapTimeMs,
    int[] SectorTimesMs,
    Guid LapId,
    Guid SessionId,
    int LapNumber,
    DateTime SetAt,
    int ValidLaps);

public sealed record LapDeltaDto(Guid LapId, int LapNumber, int? LapTimeMs, bool IsValid, int? DeltaToBestMs);

public sealed class AnalyticsService(IAppDbContext db, SessionService sessions, TimeProvider clock)
{
    public const int ActivityDays = 100;
    public const int RecentSessionsCount = 10;

    public async Task<DashboardDto> GetDashboardAsync(Guid userId, CancellationToken ct)
    {
        // Days are counted in the user's time zone (preference in Settings), not in UTC.
        var tzId = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.TimeZone).FirstOrDefaultAsync(ct);
        var tz = ResolveTimeZone(tzId);
        DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), tz));

        var today = LocalDate(clock.GetUtcNow().UtcDateTime);
        var since = today.AddDays(-(ActivityDays - 1));

        var sessionRows = (await db.Sessions.AsNoTracking().Where(s => s.UserId == userId)
                .Select(s => new { s.Id, s.StartedAt, s.DurationMs, s.TrackId, s.CarId }).ToListAsync(ct))
            .Select(s => new { s.Id, Day = LocalDate(s.StartedAt), s.DurationMs, s.TrackId, s.CarId }).ToList();
        var lapRows = (await db.Laps.AsNoTracking().Where(l => l.UserId == userId && l.LapTimeMs != null)
                .Select(l => new { l.IsValid, Started = l.StartedAt ?? l.Session!.StartedAt }).ToListAsync(ct))
            .Select(l => new { l.IsValid, Day = LocalDate(l.Started) }).ToList();

        DashboardTotalsDto Totals(Func<DateOnly, bool> inRange)
        {
            var s = sessionRows.Where(x => inRange(x.Day)).ToList();
            var l = lapRows.Where(x => inRange(x.Day)).ToList();
            return new DashboardTotalsDto(s.Count, l.Count, l.Count(x => x.IsValid), s.Sum(x => x.DurationMs),
                s.Select(x => x.TrackId).Distinct().Count(), s.Select(x => x.CarId).Distinct().Count());
        }

        var lapsByDay = lapRows.GroupBy(x => x.Day).ToDictionary(g => g.Key, g => (Laps: g.Count(), Valid: g.Count(x => x.IsValid)));
        var driveByDay = sessionRows.GroupBy(x => x.Day).ToDictionary(g => g.Key, g => g.Sum(x => x.DurationMs));
        var activity = Enumerable.Range(0, ActivityDays).Select(i =>
        {
            var day = since.AddDays(i);
            var laps = lapsByDay.GetValueOrDefault(day);
            return new ActivityDayDto(day, laps.Laps, laps.Valid, driveByDay.GetValueOrDefault(day));
        }).ToList();

        var streak = ComputeStreak(sessionRows.Where(s => s.DurationMs > 0).Select(s => s.Day), today);
        var recent = await sessions.ListAsync(userId, new SessionListQuery(Page: 1, PageSize: RecentSessionsCount), ct);

        var bestRows = await db.Laps.AsNoTracking()
            .Where(l => l.UserId == userId && l.IsValid && l.LapTimeMs != null)
            .Select(l => new
            {
                l.Id,
                l.SessionId,
                LapTimeMs = l.LapTimeMs!.Value,
                SetAt = l.StartedAt ?? l.Session!.StartedAt,
                Sim = l.Session!.Simulator!.Code,
                Track = l.Session.Track!.Code,
                TrackName = l.Session.Track.Name,
                Car = l.Session.Car!.Code,
                CarName = l.Session.Car.Name,
            })
            .ToListAsync(ct);

        var bests = bestRows
            .GroupBy(x => (x.Sim, x.Track, x.Car))
            .Select(g => g.OrderBy(x => x.LapTimeMs).First())
            .OrderByDescending(x => x.SetAt)
            .Take(10)
            .Select(x => new PersonalBestDto(x.Sim, x.Track, x.TrackName, x.Car, x.CarName, x.LapTimeMs, x.Id, x.SessionId, x.SetAt))
            .ToList();

        return new DashboardDto(Totals(_ => true), Totals(d => d == today), activity, recent.Items, bests, streak, today);
    }

    /// <summary>
    /// Daily streak: consecutive days with driving. Today without driving yet keeps yesterday's streak alive
    /// (<see cref="StreakDto.DrivenToday"/> = false tells the UI to invite the user to extend it).
    /// </summary>
    internal static StreakDto ComputeStreak(IEnumerable<DateOnly> drivingDays, DateOnly today)
    {
        var days = drivingDays.ToHashSet();
        var drivenToday = days.Contains(today);
        var current = 0;
        var cursor = drivenToday ? today : today.AddDays(-1);
        while (days.Contains(cursor))
        {
            current++;
            cursor = cursor.AddDays(-1);
        }

        var longest = 0;
        foreach (var day in days)
        {
            if (days.Contains(day.AddDays(-1))) continue; // not the start of a run
            var length = 0;
            for (var d = day; days.Contains(d); d = d.AddDays(1)) length++;
            longest = Math.Max(longest, length);
        }
        return new StreakDto(current, longest, drivenToday);
    }

    internal static TimeZoneInfo ResolveTimeZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public async Task<SessionAnalyticsDto> GetSessionAsync(Guid userId, Guid sessionId, CancellationToken ct)
    {
        var detail = await sessions.GetAsync(userId, sessionId, ct);
        var laps = detail.Laps;

        var timed = laps.Where(l => l.LapTimeMs is > 0).ToList();
        var valid = timed.Where(l => l.IsValid).ToList();
        var validTimes = valid.Select(l => l.LapTimeMs!.Value).ToList();
        int? best = validTimes.Count > 0 ? validTimes.Min() : null;
        var pace = valid.Where(l => l.Kind is null or Lap.PaceKind).ToList();
        var paceTimes = pace.Select(l => l.LapTimeMs!.Value).ToList();

        var sectorCount = valid.Select(l => l.SectorTimesMs.Length).DefaultIfEmpty(0).Max();
        var sectors = Enumerable.Range(0, sectorCount).Select(i =>
        {
            var values = valid.Where(l => l.SectorTimesMs.Length > i && l.SectorTimesMs[i] > 0).Select(l => l.SectorTimesMs[i]).ToList();
            return new SectorStatDto(i + 1, values.Count > 0 ? values.Min() : null, values.Count > 0 ? (int)values.Average() : null);
        }).ToList();
        int? optimal = sectors.Count > 0 && sectors.All(s => s.BestMs is not null) ? sectors.Sum(s => s.BestMs!.Value) : null;

        var results = laps.Where(l => l.Result is not null).Select(l => l.Result!).ToList();

        var s = detail.Session;
        var pb = await db.Laps.AsNoTracking()
            .Where(l => l.UserId == userId && l.IsValid && l.LapTimeMs > 0
                        && l.Session!.SimulatorId == s.Simulator.Id && l.Session.TrackId == s.Track.Id && l.Session.CarId == s.Car.Id)
            .OrderBy(l => l.LapTimeMs).ThenBy(l => l.CreatedAt)
            .Select(l => new { l.Id, l.LapTimeMs })
            .FirstOrDefaultAsync(ct);

        return new SessionAnalyticsDto(
            sessionId,
            timed.Count,
            valid.Count,
            best,
            validTimes.Count > 0 ? (int)validTimes.Average() : null,
            StdDev(paceTimes),
            optimal,
            results.Select(r => r.MaxSpeedKph).Max(),
            Mean(results.Select(r => r.AvgSpeedKph)),
            Mean(results.Select(r => r.FullThrottleRatio)),
            Mean(results.Select(r => r.BrakingRatio)),
            sectors,
            laps.Select(l => new LapDeltaDto(l.Id, l.LapNumber, l.LapTimeMs, l.IsValid,
                best is not null && l.LapTimeMs is not null ? l.LapTimeMs - best : null)).ToList(),
            pb?.LapTimeMs,
            pb?.Id,
            pace.Count,
            pace.Count(l => l.Kind is null),
            paceTimes.Count > 0 ? (int)paceTimes.Average() : null,
            Trend(pace.Select(l => (l.LapNumber, l.LapTimeMs!.Value)).ToList()));
    }

    /// <summary>Personal records: the best valid lap per simulator + track + car, optionally for one simulator.</summary>
    public async Task<IReadOnlyList<LeaderboardEntryDto>> GetLeaderboardAsync(Guid userId, string? simulator, CancellationToken ct)
    {
        var query = db.Laps.AsNoTracking().Where(l => l.UserId == userId && l.IsValid && l.LapTimeMs > 0);
        if (!string.IsNullOrWhiteSpace(simulator))
        {
            var code = simulator.Trim().ToLowerInvariant();
            query = query.Where(l => l.Session!.Simulator!.Code == code);
        }

        var rows = await query
            .Select(l => new
            {
                l.Id,
                l.SessionId,
                l.LapNumber,
                LapTimeMs = l.LapTimeMs!.Value,
                l.SectorTimesMs,
                l.CreatedAt,
                SetAt = l.StartedAt ?? l.Session!.StartedAt,
                Sim = new { l.Session!.SimulatorId, l.Session.Simulator!.Code, l.Session.Simulator.Name },
                Track = new { l.Session.TrackId, l.Session.Track!.Code, l.Session.Track.Name },
                Car = new { l.Session.CarId, l.Session.Car!.Code, l.Session.Car.Name },
            })
            .ToListAsync(ct);

        return rows
            .GroupBy(x => (x.Sim.SimulatorId, x.Track.TrackId, x.Car.CarId))
            .Select(g =>
            {
                var b = g.OrderBy(x => x.LapTimeMs).ThenBy(x => x.CreatedAt).First();
                return new LeaderboardEntryDto(
                    new CatalogRefDto(b.Sim.SimulatorId, b.Sim.Code, b.Sim.Name),
                    new CatalogRefDto(b.Track.TrackId, b.Track.Code, b.Track.Name),
                    new CatalogRefDto(b.Car.CarId, b.Car.Code, b.Car.Name),
                    b.LapTimeMs, b.SectorTimesMs, b.Id, b.SessionId, b.LapNumber, b.SetAt, g.Count());
            })
            .OrderBy(e => e.Simulator.Code).ThenBy(e => e.Track.Name).ThenBy(e => e.LapTimeMs)
            .ToList();
    }

    internal static double? StdDev(IReadOnlyList<int> values)
    {
        if (values.Count < 2) return null;
        var mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
    }

    /// <summary>With fewer laps a single one decides the slope.</summary>
    internal const int MinTrendLaps = 5;

    internal static double? Trend(IReadOnlyList<(int Number, int Ms)> laps)
    {
        if (laps.Count < MinTrendLaps) return null;
        var (x, y) = (laps.Average(l => l.Number), laps.Average(l => l.Ms));
        return laps.Sum(l => (l.Number - x) * (l.Ms - y)) / laps.Sum(l => (l.Number - x) * (l.Number - x));
    }

    private static float? Mean(IEnumerable<float?> values)
    {
        var list = values.Where(v => v is not null).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Average();
    }
}
