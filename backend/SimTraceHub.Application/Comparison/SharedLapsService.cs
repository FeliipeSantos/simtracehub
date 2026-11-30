using Microsoft.EntityFrameworkCore;
using SimTraceHub.Application.Common;
using SimTraceHub.Application.Sessions;
using SimTraceHub.Application.Telemetry;
using SimTraceHub.Domain.Catalog;

namespace SimTraceHub.Application.Comparison;

/// <summary>A valid lap that can be added to the lap view: the driver's own, or one shared by another driver.</summary>
public sealed record LapCandidateDto(LapDto Lap, SessionSummaryDto Session, string Driver, bool IsMine);

public sealed record LapCandidateQuery(string Simulator, string Track, string? Car = null, bool MineOnly = false, int Limit = 100);

/// <summary>
/// Comparing against other drivers. A driver's laps are visible to others only while that driver shares them
/// (<see cref="Domain.Identity.User.ShareLaps"/>). What others see: display name, car, track, date, lap time, validity,
/// sectors, conditions and that lap's telemetry. Sessions, devices and everything else stay private.
/// </summary>
public sealed class SharedLapsService(IAppDbContext db, TelemetryQueryService telemetry)
{
    public const int MaxLimit = 200;

    public async Task<IReadOnlyList<LapCandidateDto>> ListCandidatesAsync(Guid viewerId, LapCandidateQuery query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query.Simulator) || string.IsNullOrWhiteSpace(query.Track))
            throw ValidationException.Single("track", "simulator and track are required.");
        var sim = CatalogCode.Normalize(query.Simulator);
        var track = CatalogCode.Normalize(query.Track);
        var car = string.IsNullOrWhiteSpace(query.Car) ? null : CatalogCode.Normalize(query.Car);
        var limit = Math.Clamp(query.Limit, 1, MaxLimit);

        var q = db.Laps.AsNoTracking()
            .Include(l => l.Result)
            .Include(l => l.Session!).ThenInclude(s => s.Simulator)
            .Include(l => l.Session!).ThenInclude(s => s.Track)
            .Include(l => l.Session!).ThenInclude(s => s.Car)
            // Only clean (valid) timed laps are offered for comparison.
            .Where(l => l.LapTimeMs > 0 && l.IsValid && l.Session!.Simulator!.Code == sim && l.Session.Track!.Code == track);
        if (car is not null) q = q.Where(l => l.Session!.Car!.Code == car);
        q = query.MineOnly
            ? q.Where(l => l.UserId == viewerId)
            : q.Where(l => l.UserId == viewerId || db.Users.Any(u => u.Id == l.UserId && u.ShareLaps && u.IsActive));

        var laps = await q.OrderBy(l => l.LapTimeMs).ThenBy(l => l.CreatedAt).Take(limit).ToListAsync(ct);
        var ownerIds = laps.Select(l => l.UserId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ownerIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.DisplayName, ct);

        return laps.Select(l =>
        {
            var mine = l.UserId == viewerId;
            var summary = l.Session!.ToSummary();
            // Other drivers' internals (device, client session id) are not exposed.
            if (!mine) summary = summary with { DeviceId = null, ClientSessionId = string.Empty };
            return new LapCandidateDto(l.ToDto(), summary, names.GetValueOrDefault(l.UserId, "Piloto"), mine);
        }).ToList();
    }

    /// <summary>One valid lap visible to the viewer (own, or shared by its driver), as shown in the comparison list.</summary>
    public async Task<LapCandidateDto> GetCandidateAsync(Guid viewerId, Guid lapId, CancellationToken ct)
    {
        var lap = await db.Laps.AsNoTracking()
                      .Include(l => l.Result)
                      .Include(l => l.Session!).ThenInclude(s => s.Simulator)
                      .Include(l => l.Session!).ThenInclude(s => s.Track)
                      .Include(l => l.Session!).ThenInclude(s => s.Car)
                      .Where(l => l.Id == lapId && l.LapTimeMs > 0 && l.IsValid)
                      .Where(l => l.UserId == viewerId || db.Users.Any(u => u.Id == l.UserId && u.ShareLaps && u.IsActive))
                      .FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Lap");
        var mine = lap.UserId == viewerId;
        var driver = await db.Users.AsNoTracking().Where(u => u.Id == lap.UserId).Select(u => u.DisplayName).FirstAsync(ct);
        var summary = lap.Session!.ToSummary();
        if (!mine) summary = summary with { DeviceId = null, ClientSessionId = string.Empty };
        return new LapCandidateDto(lap.ToDto(), summary, driver, mine);
    }

    /// <summary>Telemetry of one lap: the viewer's own, or a lap whose owner shares laps. Otherwise "not found".</summary>
    public async Task<TelemetrySeriesDto> GetLapTelemetryAsync(Guid viewerId, Guid lapId, string? channels, int maxPoints, CancellationToken ct)
    {
        var lap = await db.Laps.AsNoTracking()
                      .Where(l => l.Id == lapId && l.LapTimeMs > 0)
                      .Where(l => l.UserId == viewerId || (l.IsValid && db.Users.Any(u => u.Id == l.UserId && u.ShareLaps && u.IsActive)))
                      .Select(l => new { l.UserId, l.SessionId, l.LapNumber })
                      .FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Lap");
        return await telemetry.GetAsync(lap.UserId, lap.SessionId, new TelemetryQuery(lap.LapNumber, null, null, channels, maxPoints), ct);
    }

    /// <summary>Packed telemetry of one lap, with the same access rule as <see cref="GetLapTelemetryAsync"/>.</summary>
    public async Task<PackedLapDto> GetPackedLapAsync(Guid viewerId, Guid lapId, CancellationToken ct)
    {
        var lap = await db.Laps.AsNoTracking()
                      .Where(l => l.Id == lapId && l.LapTimeMs > 0)
                      .Where(l => l.UserId == viewerId || (l.IsValid && db.Users.Any(u => u.Id == l.UserId && u.ShareLaps && u.IsActive)))
                      .Select(l => new { l.UserId, l.SessionId, l.LapNumber })
                      .FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Lap");
        return await telemetry.GetPackedLapAsync(lap.UserId, lap.SessionId, lap.LapNumber, ct);
    }
}
